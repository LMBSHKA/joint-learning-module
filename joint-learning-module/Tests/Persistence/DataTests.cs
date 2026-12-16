using Data;
using Data.Seeding;
using Microsoft.EntityFrameworkCore;
using Tests.Support;

namespace Tests.Persistence;

public class DataTests
{
    [Fact]
    public async Task RepeatedSeedKeepsSingleDemoCourse()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var db = database.Open();
        await DemoData.SeedAsync(db);

        Assert.Single(await db.Courses.ToArrayAsync());
        Assert.Equal("03", (await db.Assignments.SingleAsync()).DisplayNumber);
        Assert.Equal(5, await db.Users.CountAsync());
        Assert.Equal(4, await db.TeamMemberships.CountAsync());
        Assert.Equal(["Вектор", "Орбита"], (await db.Teams.Select(t => t.Name).ToListAsync()).Order());
    }

    [Fact]
    public void PostgreSqlModelMatchesLatestMigration()
    {
        var options = new DbContextOptionsBuilder<ReviewDb>().UseNpgsql().Options;
        using var db = new ReviewDb(options);

        Assert.False(db.Database.HasPendingModelChanges());
    }
}
