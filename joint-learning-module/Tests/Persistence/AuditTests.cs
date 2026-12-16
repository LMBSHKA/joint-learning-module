using Application.Extensions;
using Application.Services.Audit;
using Data.Persistence;
using Microsoft.EntityFrameworkCore;
using Models.Enums;
using Models.Exceptions;
using Tests.Support;

namespace Tests.Persistence;

public class AuditTests
{
    [Fact]
    public async Task RollbackDiscardsChangeAndAuditEvent()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var db = database.Open();
        var course = await db.Courses.SingleAsync();
        var teacher = await db.CourseMemberships.SingleAsync(m => m.Role == CourseRole.Teacher);
        var unitOfWork = new UnitOfWork(db);
        var audit = new AuditTrail(unitOfWork, TimeProvider.System);

        await using (var transaction = await unitOfWork.BeginTransactionAsync(default))
        {
            course.Advance(1);
            audit.Record(course.Id, teacher.UserId, "course", course.Id, "change", new { course.Version });
            await unitOfWork.SaveChangesAsync(default);
            Assert.Single(await db.AuditLog.ToArrayAsync());
            await transaction.RollbackAsync(default);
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
        var units = new[] { new UnitOfWork(first), new UnitOfWork(second) };
        var events = units.Select(unit => new AuditTrail(unit, TimeProvider.System)).ToArray();
        for (var i = 0; i < courses.Length; i++)
        {
            var course = courses[i];
            course.Advance(1);
            course.Title = $"Курс {i}";
            events[i].Record(course.Id, teacher.UserId, "course", course.Id, "rename", new { course.Title });
        }

        await units[0].SaveChangesAsync(default);
        var error = await Assert.ThrowsAsync<DomainException>(() => units[1].SaveChangesAsync(default));
        Assert.Equal("VERSION_CONFLICT", error.Code);
        Assert.Equal(2, error.CurrentVersion);
        first.ChangeTracker.Clear();
        Assert.Single(await first.AuditLog.ToArrayAsync());
        Assert.Equal("Курс 0", (await first.Courses.SingleAsync()).Title);
    }
}
