using Application;
using Microsoft.EntityFrameworkCore;
using Models;

namespace Tests;

public class AuditTests
{
    [Fact]
    public async Task RollbackDiscardsChangeAndAuditEvent()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var db = database.Open();
        var course = await db.Courses.SingleAsync();
        var teacher = await db.CourseMemberships.SingleAsync(m => m.Role == CourseRole.Teacher);
        var audit = new AuditTrail(db, TimeProvider.System);

        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            AuditTrail.Advance(course, 1);
            audit.Record(course.Id, teacher.UserId, "course", course.Id, "change", new { course.Version });
            await audit.SaveAsync(default);
            Assert.Single(await db.AuditLog.ToArrayAsync());
            await transaction.RollbackAsync();
        }
        db.ChangeTracker.Clear();
        Assert.Empty(await db.AuditLog.ToArrayAsync());
        Assert.Equal(1, (await db.Courses.SingleAsync()).Version);
    }

    [Fact]
    public async Task LostUpdateReportsActualVersionAndDiscardsSecondAuditEvent()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var first = database.Open();
        await using var second = database.Open();
        var teacher = await first.CourseMemberships.SingleAsync(m => m.Role == CourseRole.Teacher);
        var courses = new[] { await first.Courses.SingleAsync(), await second.Courses.SingleAsync() };
        var events = new[] { new AuditTrail(first, TimeProvider.System), new AuditTrail(second, TimeProvider.System) };
        for (var i = 0; i < courses.Length; i++)
        {
            var course = courses[i];
            AuditTrail.Advance(course, 1);
            course.Title = $"Курс {i}";
            events[i].Record(course.Id, teacher.UserId, "course", course.Id, "rename", new { course.Title });
        }

        await events[0].SaveAsync(default);
        var error = await Assert.ThrowsAsync<DomainException>(() => events[1].SaveAsync(default));
        Assert.Equal("VERSION_CONFLICT", error.Code);
        Assert.Equal(2, error.CurrentVersion);
        first.ChangeTracker.Clear();
        Assert.Single(await first.AuditLog.ToArrayAsync());
        Assert.Equal("Курс 0", (await first.Courses.SingleAsync()).Title);
    }
}
