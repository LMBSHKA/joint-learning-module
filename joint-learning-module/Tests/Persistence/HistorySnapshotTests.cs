using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using Application.DTO.Entries;
using Application.Enums;
using Application.Services.Audit;
using Application.Services.Courses;
using Application.Services.Teams;
using Data;
using Data.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Tests.Support;
using ReviewCard = Application.DTO.Entries.Review;

namespace Tests.Persistence;

public class HistorySnapshotTests
{
    [Fact]
    public async Task PostgreSqlHistoryCannotCombineFormerReviewerRightsWithNewReviewerEvents()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var check = database.Open();
        if (!check.Database.IsNpgsql())
            return;

        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var orbit = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var vector = cycle.Entries.Single(e => e.Team.Name == "Вектор");
        var replace = new ReplacementInput(orbit.Version, AssignmentRole.Reviewer, vector.Coordinator.Id, "Замена");
        var options = new DbContextOptionsBuilder<ReviewDb>();
        database.Configure(options);
        options.AddInterceptors(new BeforeAuditRead(async () =>
        {
            var url = $"{Submission.Card(orbit.Id)}/replacements";
            var response = await api.SignIn("teacher").PostAsJsonAsync(url, replace, Workflow.Json);
            var changed = await response.ReadAsync<Entry>();
            var complete = new CompleteReviewInput(changed.Summary.Version);
            await (await api.SignIn("ivan").PostAsJsonAsync(Remarks.Complete(orbit.Id), complete)).ReadAsync<ReviewCard>();
        }));

        await using var reader = new ReviewDb(options.Options);
        var unit = new UnitOfWork(reader);
        var access = new CourseAccessService(unit);
        Assert.True(await access.AuthenticateAsync("demo:vera", default));
        var events = new CycleEvents(unit, access, new TeamDirectory(unit, access));
        var snapshot = await events.HistoryAsync(cycle.Id, orbit.Id, null, default);
        Assert.Equal("submitVersion", Assert.Single(snapshot.Items).Action);
        Assert.True(await check.AuditLog.AnyAsync(a => a.EntityId == orbit.Id && a.Action == "completeReview"));
        var history = $"{Workflow.Cycle(cycle.Id)}/history?entryId={orbit.Id}";
        Assert.Equal(HttpStatusCode.NotFound, (await api.SignIn("vera").GetAsync(history)).StatusCode);
    }

    private sealed class BeforeAuditRead(Func<Task> write) : DbCommandInterceptor
    {
        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("audit_log", StringComparison.Ordinal))
                await write();
            return result;
        }
    }
}
