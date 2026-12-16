using Data.Persistence;
using Data.Seeding;
using Microsoft.EntityFrameworkCore;
using Models.Entities;
using Tests.Support;

namespace Tests.Persistence;

public class UnitOfWorkTests
{
    [Fact]
    public async Task OnlyTrackedChangesAreSaved()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var db = database.Open();
        var unit = new UnitOfWork(db);
        var id = DemoData.AssignmentId;

        var snapshot = await unit.Assignments.GetByIdAsync(id, default);
        Assert.NotNull(snapshot);
        var original = snapshot.Title;
        snapshot.Title = "Изменение только в памяти";
        await unit.SaveChangesAsync(default);

        var tracked = await unit.Assignments.FindForUpdateAsync(id, default);
        Assert.NotNull(tracked);
        Assert.Equal(original, tracked.Title);
        tracked.Title = "Новое название";
        await unit.SaveChangesAsync(default);

        await using var other = database.Open();
        Assert.Equal(tracked.Title, (await other.Assignments.SingleAsync()).Title);
    }

    [Fact]
    public async Task RepositoriesShareOneTransactionAcrossMultipleSaves()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var db = database.Open();
        var unit = new UnitOfWork(db);
        var course = new Course { Title = "Курс", Term = "Осень", Timezone = "UTC" };
        var team = new Team { Course = course, Name = "Группа" };

        await using (var transaction = await unit.BeginTransactionAsync(default))
        {
            unit.Courses.Add(course);
            await unit.SaveChangesAsync(default);
            unit.Teams.Add(team);
            await unit.SaveChangesAsync(default);
            Assert.Single(await unit.Teams.ListForCourseAsync(course.Id, null, default));
            await transaction.RollbackAsync(default);
        }

        await using var other = database.Open();
        Assert.False(await other.Courses.AnyAsync(c => c.Id == course.Id));
        Assert.False(await other.Teams.AnyAsync(t => t.Id == team.Id));
    }
}
