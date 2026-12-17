using Data;
using Data.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Models.Entities;
using Models.Enums;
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
    public async Task AccountsUpgradePreservesUsersWithoutCreatingCredentials()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var db = database.Open();
        if (db.Database.IsNpgsql())
            await db.Database.MigrateAsync("AddReviewExceptions");
        var users = await db.Users.AsNoTracking().OrderBy(u => u.Id).Select(u => new { u.Id, u.Subject }).ToArrayAsync();
        if (db.Database.IsNpgsql())
            await db.Database.MigrateAsync();
        Assert.Equal(users, await db.Users.AsNoTracking().OrderBy(u => u.Id).Select(u => new { u.Id, u.Subject }).ToArrayAsync());
        Assert.Equal(5, await db.CourseMemberships.CountAsync());
        Assert.False(await db.LocalAccounts.AnyAsync());
        Assert.False(await db.AuthSessions.AnyAsync());
    }

    [Fact]
    public void PostgreSqlModelMatchesLatestMigration()
    {
        var options = new DbContextOptionsBuilder<ReviewDb>().UseNpgsql().Options;
        using var db = new ReviewDb(options);

        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task ReviewCompletionsUpgradePreservesExistingAssignmentsAndPinnedVersions()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var review = await api.OpenReviewAsync(database);
        await using var db = database.Open();
        if (db.Database.IsNpgsql())
        {
            await db.Database.MigrateAsync("AddWorkVersions");
            await db.Database.MigrateAsync();
        }

        Assert.Equal(2, await db.ReviewerAssignments.CountAsync());
        Assert.False(await db.ReviewCompletions.AnyAsync());
        var entries = await db.ReviewEntries.ToDictionaryAsync(e => e.Id);
        foreach (var entry in review.Entries)
            Assert.Equal(entry.ReviewVersionId, entries[entry.Id].ReviewVersionId);
    }

    [Fact]
    public async Task RemarksUpgradePreservesExistingCompletionWithoutRemarks()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        await api.OpenReworkAsync(cycle, cycle.Entries.Single(e => e.Team.Name == "Орбита"));
        await using var db = database.Open();
        if (db.Database.IsNpgsql())
        {
            await db.Database.MigrateAsync("AddReviewCompletions");
            await db.Database.MigrateAsync();
        }
        Assert.False(await db.Remarks.AnyAsync());
        Assert.Equal(2, await db.ReviewCompletions.CountAsync(c => c.NoRemarks && c.RemarkCount == 0));
    }

    [Fact]
    public async Task TaskUpgradePreservesPublishedRemarkWithoutCreatingTask()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var published = await api.PublishOrbitAsync(cycle);
        await using var db = database.Open();
        if (db.Database.IsNpgsql())
        {
            await db.Database.MigrateAsync("AddRemarks");
            await db.Database.MigrateAsync();
        }
        Assert.False(await db.RemarkTasks.AnyAsync());
        Assert.Equal(published.Remark.Id, (await db.Remarks.SingleAsync()).Id);
        await api.AcceptOrbitAsync(published);
        Assert.Equal(published.Remark.Id, (await db.RemarkTasks.SingleAsync()).RemarkId);
    }

    [Fact]
    public async Task AttemptUpgradePreservesAssignedTaskAndAllowsFirstSubmission()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        await using var db = database.Open();
        if (db.Database.IsNpgsql())
        {
            await db.Database.MigrateAsync("AddRemarkTasks");
            await db.Database.MigrateAsync();
        }
        Assert.False(await db.CorrectionAttempts.AnyAsync());
        Assert.Equal(card.Task!.Id, (await db.RemarkTasks.SingleAsync()).Id);
        var response = await api.Client.AttemptAsync(card.Remark.Id, Corrections.Input(card), Guid.NewGuid());
        Assert.Equal(System.Net.HttpStatusCode.Created, response.StatusCode);
        var attempt = await db.CorrectionAttempts.SingleAsync();
        Assert.Equal(card.AvailableVersions[0].Id, attempt.WorkVersionId);
    }

    [Fact]
    public async Task ExceptionUpgradePreservesAttemptsAndConstrainsTargetsToTheirEntryAndCycle()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        var attempt = await api.SubmitCorrectionAsync(card);
        await using var db = database.Open();
        if (db.Database.IsNpgsql())
        {
            await db.Database.MigrateAsync("AddCorrectionAttempts");
            await db.Database.MigrateAsync();
        }
        Assert.False(await db.ReviewExceptions.AnyAsync());
        Assert.Equal(attempt.Id, (await db.CorrectionAttempts.SingleAsync()).Id);
        Assert.Equal(card.Task!.Id, (await db.RemarkTasks.SingleAsync()).Id);
        var teacher = await db.Users.SingleAsync(u => u.Subject == "demo:teacher");
        var other = await db.ReviewEntries.SingleAsync(e => e.Id != card.Entry.Id);
        ReviewException Item(Guid cycleId, Guid entryId, IssueTarget type, Guid targetId, Guid? remarkId = null) =>
            new()
            {
                CycleId = cycleId, ReviewEntryId = entryId, TargetType = type, TargetId = targetId, RemarkId = remarkId,
                CreatedBy = teacher.Id, CreatedAt = DateTimeOffset.UtcNow, Reason = "Основание"
            };
        foreach (var invalid in new[]
        {
            Item(Guid.NewGuid(), other.Id, IssueTarget.Work, other.Id),
            Item(card.Cycle.Id, other.Id, IssueTarget.Review, card.Entry.Id),
            Item(card.Cycle.Id, other.Id, IssueTarget.Remark, card.Remark.Id, card.Remark.Id),
            Item(card.Cycle.Id, card.Entry.Id, IssueTarget.Remark, card.Remark.Id)
        })
        {
            db.ReviewExceptions.Add(invalid);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            db.ChangeTracker.Clear();
        }

        db.ReviewExceptions.Add(Item(card.Cycle.Id, card.Entry.Id, IssueTarget.Remark, card.Remark.Id, card.Remark.Id));
        await db.SaveChangesAsync();
        db.ReviewExceptions.Add(Item(card.Cycle.Id, card.Entry.Id, IssueTarget.Remark, card.Remark.Id, card.Remark.Id));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(1, await db.ReviewExceptions.CountAsync());
    }

    [Fact]
    public void PostgreSqlCanGenerateWorkVersionUpgradeAndRollback()
    {
        var options = new DbContextOptionsBuilder<ReviewDb>().UseNpgsql().Options;
        using var db = new ReviewDb(options);
        var migrator = db.GetService<IMigrator>();
        var upgrade = migrator.GenerateScript("AddArtifacts", "AddWorkVersions");
        var rollback = migrator.GenerateScript("AddWorkVersions", "AddArtifacts");

        Assert.Contains("CREATE TABLE work_versions", upgrade);
        Assert.Contains("review_version_id", upgrade);
        Assert.Contains("CREATE TABLE work_versions", migrator.GenerateScript());
        Assert.Contains("DROP TABLE work_versions", rollback);
    }
}
