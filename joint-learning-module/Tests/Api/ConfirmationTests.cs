using System.Net;
using System.Net.Http.Json;
using Application.DTO.Cycles;
using Application.DTO.Remarks;
using Application.Enums;
using Microsoft.EntityFrameworkCore;
using Models.Enums;
using Tests.Support;

namespace Tests.Api;

public class ConfirmationTests
{
    [Fact]
    public async Task IndependentReviewerConfirmsTheSubmittedVersionAndTeacherClosesTheCycle()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        var attempt = await api.SubmitCorrectionAsync(card);
        var command = $"{Corrections.Attempt(attempt.RemarkId, attempt.Id)}/confirm";
        var input = new ConfirmAttemptInput(attempt.Version);
        foreach (var name in new[] { "teacher", "mila", "oleg" })
        {
            var client = api.SignIn(name);
            var visible = await (await client.GetAsync(Remarks.Card(attempt.RemarkId))).ReadAsync<RemarkCard>();
            Assert.DoesNotContain(AllowedAction.ConfirmAttempt, visible.AllowedActions);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(command, input)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await api.SignIn("ivan").PostAsJsonAsync(command, input)).StatusCode);
        var third = await api.SignIn("mila").HandInAsync(card.Entry);
        Assert.Equal(3, third.Summary.LatestVersionNumber);
        var reviewer = api.SignIn("vera");
        var pending = await (await reviewer.GetAsync(Remarks.Card(attempt.RemarkId))).ReadAsync<RemarkCard>();
        Assert.Contains(AllowedAction.ConfirmAttempt, pending.AllowedActions);
        var stale = await reviewer.PostAsJsonAsync(command, new ConfirmAttemptInput(card.Version));
        Assert.Contains("VERSION_CONFLICT", await stale.Content.ReadAsStringAsync());
        var responses = await Task.WhenAll(reviewer.PostAsJsonAsync(command, input), reviewer.PostAsJsonAsync(command, input));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        var confirmed = await Assert.Single(responses, r => r.IsSuccessStatusCode).ReadAsync<RemarkCard>();
        Assert.Equal(input.ExpectedVersion + 1, confirmed.Version);
        Assert.Equal(RemarkState.Confirmed, confirmed.Remark.State);
        Assert.Empty(confirmed.AllowedActions);
        var decision = Assert.Single(confirmed.Attempts);
        Assert.Equal(attempt.Id, decision.Id);
        Assert.Equal(attempt.WorkVersionId, decision.WorkVersionId);
        Assert.Equal(2, decision.VersionNumber);
        Assert.Equal(AttemptState.Confirmed, decision.State);
        Assert.Equal(card.Entry.Reviewer, decision.Reviewer);
        Assert.NotNull(decision.DecidedAt);
        var repeated = await reviewer.PostAsJsonAsync(command, new ConfirmAttemptInput(confirmed.Version));
        Assert.Contains("TRANSITION_BLOCKED", await repeated.Content.ReadAsStringAsync());

        var teacher = api.SignIn("teacher");
        var cycle = Workflow.Cycle(card.Cycle.Id);
        var counts = new Counts(2, 2, 2, 1, 0, 1);
        var ready = await (await teacher.GetAsync($"{cycle}/readiness?action=close")).ReadAsync<Readiness>();
        Assert.True(ready.CanProceed);
        Assert.Equal(counts, ready.Counts);
        var preview = await (await teacher.GetAsync($"{cycle}/result")).ReadAsync<CycleResult>();
        Assert.Equal(counts, preview.Counts);
        Assert.Null(preview.ClosedAt);
        var closed = await (await teacher.PostAsJsonAsync($"{cycle}/close", new CloseInput(ready.Cycle.Version)))
            .ReadAsync<Cycle>();
        Assert.Equal(CycleState.Completed, closed.State);
        Assert.Equal(counts, closed.Counts);
        var result = await (await api.SignIn("mila").GetAsync($"{cycle}/result")).ReadAsync<CycleResult>();
        Assert.Equal(new Counts(1, 1, 1, 1, 0, 1), result.Counts);
        Assert.NotNull(result.ClosedAt);
        await using var db = database.Open();
        var saved = await db.CorrectionAttempts.SingleAsync();
        var assignment = await db.ReviewerAssignments.SingleAsync(a => a.Id == saved.ReviewerAssignmentId);
        Assert.Equal(card.Entry.Reviewer!.Id, assignment.ReviewerId);
        Assert.Equal(attempt.WorkVersionId, saved.WorkVersionId);
        var audit = await db.AuditLog.SingleAsync(a => a.Action == "confirmAttempt");
        Assert.Equal(assignment.ReviewerId, audit.ActorId);
        Assert.Contains(attempt.WorkVersionId.ToString(), audit.Changes);
    }

    [Fact]
    public async Task AnotherOpenRemarkBlocksClosureAndCannotBeUsedToAddressThePendingAttempt()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var first = await api.PublishOrbitAsync(cycle);
        var extra = Remarks.Input(cycle, first.Entry) with { Problem = "Нет списка ссылок" };
        var other = await (await api.Client.PublishAsync(first.Entry.Id, extra, Guid.NewGuid()))
            .ReadAsync<RemarkCard>(HttpStatusCode.Created);
        var accepted = await api.AcceptOrbitAsync(first);
        var rework = await api.OpenReworkAsync(cycle, accepted.Entry);
        await api.SignIn("mila").HandInAsync(rework.Entries.Single(e => e.Id == first.Entry.Id));
        var card = await (await api.SignIn("oleg").GetAsync(Remarks.Card(first.Remark.Id))).ReadAsync<RemarkCard>();
        var attempt = await api.SubmitCorrectionAsync(card);
        var reviewer = api.SignIn("vera");
        var wrong = $"{Corrections.Attempt(other.Remark.Id, attempt.Id)}/confirm";
        var input = new ConfirmAttemptInput(attempt.Version);
        Assert.Equal(HttpStatusCode.NotFound, (await reviewer.PostAsJsonAsync(wrong, input)).StatusCode);
        var command = $"{Corrections.Attempt(first.Remark.Id, attempt.Id)}/confirm";
        await (await reviewer.PostAsJsonAsync(command, input)).ReadAsync<RemarkCard>();
        var path = Workflow.Cycle(cycle.Id);
        var teacher = api.SignIn("teacher");
        var check = await (await teacher.GetAsync($"{path}/readiness?action=close")).ReadAsync<Readiness>();
        Assert.False(check.CanProceed);
        Assert.Equal(new Counts(2, 2, 2, 2, 1, 1), check.Counts);
        Assert.Equal(other.Remark.Id, Assert.Single(check.Blockers).TargetId);
        var blocked = await teacher.PostAsJsonAsync($"{path}/close", new CloseInput(rework.Version));
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
    }

    [Fact]
    public async Task ReviewerNeedsAnActiveAssignmentAndUnexpiredReworkDeadline()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        var attempt = await api.SubmitCorrectionAsync(card);
        var command = $"{Corrections.Attempt(attempt.RemarkId, attempt.Id)}/confirm";
        var input = new ConfirmAttemptInput(attempt.Version);
        var reviewer = api.SignIn("vera");
        await using var db = database.Open();
        await db.ReviewCycles.ExecuteUpdateAsync(s => s.SetProperty(c => c.ReworkDueAt, DateTimeOffset.UtcNow));
        var expired = await reviewer.PostAsJsonAsync(command, input);
        Assert.Contains("DEADLINE_EXPIRED", await expired.Content.ReadAsStringAsync());
        var visible = await (await reviewer.GetAsync(Remarks.Card(attempt.RemarkId))).ReadAsync<RemarkCard>();
        Assert.DoesNotContain(AllowedAction.ConfirmAttempt, visible.AllowedActions);
        await db.ReviewerAssignments.Where(a => a.ReviewEntryId == card.Entry.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.EndedAt, DateTimeOffset.UtcNow));
        Assert.Equal(HttpStatusCode.NotFound, (await reviewer.PostAsJsonAsync(command, input)).StatusCode);
        Assert.Equal(AttemptState.Pending, (await db.CorrectionAttempts.SingleAsync()).State);
        Assert.Equal(RemarkState.InReview, (await db.Remarks.SingleAsync()).State);
        Assert.False(await db.AuditLog.AnyAsync(a => a.Action == "confirmAttempt"));
    }
}
