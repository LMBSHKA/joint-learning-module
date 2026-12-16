using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.DTO.Cycles;
using Application.DTO.Entries;
using Application.DTO.Remarks;
using Application.Enums;
using Microsoft.EntityFrameworkCore;
using Tests.Support;
using ReviewCard = Application.DTO.Entries.Review;

namespace Tests.Api;

public class ReplacementTests
{
    [Fact]
    public async Task ReplacingCoordinatorDuringSubmissionKeepsMembershipButTransfersUploadAndSubmission()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.SignIn("teacher").StartAsync(database);
        var orbit = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var oleg = cycle.Entries.Single(e => e.Team.Name == "Вектор").Reviewer!;
        Assert.Contains(AllowedAction.ReplaceAssignment, orbit.AllowedActions);
        var upload = await api.SignIn("mila").UploadAsync(orbit.Id);
        await api.Client.CheckAsync(upload.Id);
        var input = new ReplacementInput(orbit.Version, AssignmentRole.Coordinator, oleg.Id, "  Смена координатора  ");
        var changed = await (await ReplaceAsync(api.SignIn("teacher"), orbit.Id, input)).ReadAsync<Entry>();
        Assert.Equal(orbit.Version + 1, changed.Summary.Version);
        Assert.Equal(oleg, changed.Summary.Coordinator);
        Assert.Equal(orbit.Reviewer, changed.Summary.Reviewer);
        Assert.Equal(orbit.AssignmentReason, changed.Summary.AssignmentReason);
        var change = Assert.Single(changed.Replacements);
        Assert.Equal(orbit.Coordinator, change.Previous);
        Assert.Equal(oleg, change.Current);
        Assert.Equal(input.Reason.Trim(), change.Reason);
        var previous = api.SignIn("mila");
        var visible = await (await previous.GetAsync(Submission.Card(orbit.Id))).ReadAsync<Entry>();
        Assert.Contains(Role.Member, visible.Summary.Roles);
        Assert.DoesNotContain(Role.Coordinator, visible.Summary.Roles);
        Assert.DoesNotContain(AllowedAction.UploadFile, visible.Summary.AllowedActions);
        Assert.Empty(visible.Replacements);
        Assert.Equal(HttpStatusCode.Forbidden, (await previous.GetAsync(Submission.Status(upload.Id))).StatusCode);
        var denied = await previous.SubmitAsync(changed.Summary, upload.Id, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        var coordinator = api.SignIn("oleg");
        var otherFile = await coordinator.SubmitAsync(changed.Summary, upload.Id, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.NotFound, otherFile.StatusCode);
        var submitted = await coordinator.HandInAsync(changed.Summary);
        Assert.Equal(oleg, Assert.Single(submitted.Versions).Author);
        var back = input with { ExpectedVersion = submitted.Summary.Version, UserId = orbit.Coordinator.Id };
        var restored = await (await ReplaceAsync(api.SignIn("teacher"), orbit.Id, back)).ReadAsync<Entry>();
        Assert.Equal(oleg, Assert.Single(restored.Versions).Author);
        Assert.Equal(2, restored.Replacements.Length);
        Assert.Equal(change, restored.Replacements[0]);
        Assert.Equal(oleg, restored.Replacements[1].Previous);
        await using var db = database.Open();
        Assert.Equal(1, await db.ReviewerAssignments.CountAsync(a => a.ReviewEntryId == orbit.Id));
        Assert.Equal(2, await db.AuditLog.CountAsync(a => a.Action == "replaceAssignment" && a.ActorId == change.Teacher.Id));
    }

    [Fact]
    public async Task OpenReviewTransfersFutureActionsWithoutChangingEarlierAuthors()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var first = await api.PublishOrbitAsync(cycle);
        var vector = cycle.Entries.Single(e => e.Team.Name == "Вектор");
        var orbit = first.Entry;
        var input = new ReplacementInput(orbit.Version, AssignmentRole.Reviewer, vector.Coordinator.Id, "Замена");
        var changed = await (await ReplaceAsync(api.SignIn("teacher"), orbit.Id, input)).ReadAsync<Entry>();
        var previous = api.SignIn("vera");
        var path = Remarks.Card(first.Remark.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await previous.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await previous.GetAsync(Submission.FileUrl(first.ReviewVersionId))).StatusCode);
        var publish = Remarks.Input(cycle, changed.Summary) with { Problem = "Нет источника" };
        var denied = await previous.PublishAsync(orbit.Id, publish, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        var reviewer = api.SignIn("ivan");
        var original = await (await reviewer.GetAsync(path)).ReadAsync<RemarkCard>();
        Assert.Equal(first.Author, original.Author);
        Assert.DoesNotContain(AllowedAction.ClarifyRemark, original.AllowedActions);
        var clarify = new ClarificationInput(original.Version, "Чужое уточнение");
        Assert.Equal(HttpStatusCode.Forbidden, (await reviewer.PostAsJsonAsync($"{path}/clarifications", clarify)).StatusCode);
        var second = await (await reviewer.PublishAsync(orbit.Id, publish, Guid.NewGuid()))
            .ReadAsync<RemarkCard>(HttpStatusCode.Created);
        Assert.Equal(vector.Coordinator, second.Author);
        var coordinator = new ReplacementInput(second.Entry.Version, AssignmentRole.Coordinator, vector.Reviewer!.Id,
            "Изменился состав команды");
        await (await ReplaceAsync(api.SignIn("teacher"), orbit.Id, coordinator)).ReadAsync<Entry>();
        var dispute = new DisputeInput(first.Version, "Не согласны");
        var refused = await api.SignIn("mila").PostAsJsonAsync($"{path}/dispute", dispute);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        var disputed = await (await api.SignIn("oleg").PostAsJsonAsync($"{path}/dispute", dispute)).ReadAsync<RemarkCard>();
        Assert.Equal(vector.Reviewer, disputed.Dispute!.Author);
        Assert.Equal(first.Author, disputed.Author);
    }

    [Fact]
    public async Task CompletedReviewStaysCreditedToOriginalReviewerAcrossBothTransitions()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var orbit = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var vector = cycle.Entries.Single(e => e.Team.Name == "Вектор");
        var complete = Remarks.Complete(orbit.Id);
        var done = await (await api.SignIn("vera").PostAsJsonAsync(complete, new CompleteReviewInput(orbit.Version)))
            .ReadAsync<ReviewCard>();
        await (await api.SignIn("oleg").PostAsJsonAsync(Remarks.Complete(vector.Id), new CompleteReviewInput(vector.Version)))
            .ReadAsync<ReviewCard>();
        var input = new ReplacementInput(done.Entry.Version, AssignmentRole.Reviewer, vector.Coordinator.Id, "Отсутствие");
        var changed = await (await ReplaceAsync(api.SignIn("teacher"), orbit.Id, input)).ReadAsync<Entry>();
        Assert.Equal(orbit.Reviewer, changed.Summary.ReviewCompletedBy);
        Assert.Equal(vector.Coordinator, changed.Summary.Reviewer);
        Assert.Equal(ReviewState.CompletedWithoutRemarks, changed.Summary.ReviewState);
        var reviewer = api.SignIn("ivan");
        var review = await (await reviewer.GetAsync($"{Submission.Card(orbit.Id)}/review")).ReadAsync<ReviewCard>();
        Assert.Equal(done.CompletedAt, review.CompletedAt);
        Assert.True(review.NoRemarks);
        Assert.DoesNotContain(AllowedAction.PublishRemark, review.Entry.AllowedActions);
        Assert.DoesNotContain(AllowedAction.CompleteReview, review.Entry.AllowedActions);
        var again = await reviewer.PostAsJsonAsync(complete, new CompleteReviewInput(review.Entry.Version));
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        var refused = await reviewer.PublishAsync(orbit.Id, Remarks.Input(cycle, review.Entry), Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        var teacher = api.SignIn("teacher");
        var path = Workflow.Cycle(cycle.Id);
        var opened = await (await teacher.PostAsJsonAsync($"{path}/open-rework", new OpenReworkInput(cycle.Version)))
            .ReadAsync<Cycle>();
        Assert.Equal(2, opened.Counts.ReviewsCompleted);
        var closed = await (await teacher.PostAsJsonAsync($"{path}/close", new CloseInput(opened.Version))).ReadAsync<Cycle>();
        Assert.Equal(2, closed.Counts.ReviewsCompleted);
        var final = closed.Entries.Single(e => e.Id == orbit.Id);
        Assert.Equal(orbit.Reviewer, final.ReviewCompletedBy);
        Assert.DoesNotContain(AllowedAction.ReplaceAssignment, final.AllowedActions);
        var back = input with { ExpectedVersion = final.Version, UserId = orbit.Reviewer!.Id };
        Assert.Equal(HttpStatusCode.Conflict, (await ReplaceAsync(teacher, orbit.Id, back)).StatusCode);
        await using var db = database.Open();
        var assignments = await db.ReviewerAssignments.Include(a => a.Completion).Where(a => a.ReviewEntryId == orbit.Id)
            .ToArrayAsync();
        var old = Assert.Single(assignments, a => a.EndedAt.HasValue);
        var active = Assert.Single(assignments, a => !a.EndedAt.HasValue);
        Assert.Equal(old.EndedAt, active.AssignedAt);
        Assert.Equal(Assert.Single(changed.Replacements).EndedAt, active.AssignedAt);
        Assert.Equal(orbit.Reviewer.Id, old.ReviewerId);
        Assert.NotNull(old.Completion);
        Assert.Equal(done.CompletedAt, old.Completion.CompletedAt);
        var audit = await db.AuditLog.SingleAsync(a => a.Action == "completeReview" && a.EntityId == orbit.Id);
        using var details = JsonDocument.Parse(audit.Changes);
        Assert.Equal(done.CompletedAt, details.RootElement.GetProperty("completedAt").GetDateTimeOffset());
        Assert.Null(active.Completion);
    }

    [Fact]
    public async Task ReplacementDuringReworkKeepsPreviousDecisionAndTransfersPendingAttempt()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        var first = await api.SubmitCorrectionAsync(card);
        var path = Remarks.Card(card.Remark.Id);
        var command = $"{Corrections.Attempt(card.Remark.Id, first.Id)}/return";
        var returned = await (await api.SignIn("vera").PostAsJsonAsync(command,
            new ReturnAttemptInput(first.Version, "Укажите строку"))).ReadAsync<RemarkCard>();
        var next = await (await api.SignIn("oleg").GetAsync(path)).ReadAsync<RemarkCard>();
        var second = await api.SubmitCorrectionAsync(next);
        var vector = (await database.AssignmentsAsync()).Entries[1];
        var input = new ReplacementInput(card.Entry.Version, AssignmentRole.Reviewer, vector.CoordinatorId, "Замена");
        var changed = await (await ReplaceAsync(api.SignIn("teacher"), card.Entry.Id, input)).ReadAsync<Entry>();
        Assert.Equal(card.Entry.Reviewer, changed.Summary.ReviewCompletedBy);
        var confirm = $"{Corrections.Attempt(card.Remark.Id, second.Id)}/confirm";
        var decision = new ConfirmAttemptInput(second.Version);
        var denied = await api.SignIn("vera").PostAsJsonAsync(confirm, decision);
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        var saved = await (await api.SignIn("ivan").PostAsJsonAsync(confirm, decision)).ReadAsync<RemarkCard>();
        Assert.Equal(Assert.Single(returned.Attempts), saved.Attempts[0]);
        Assert.Equal(changed.Summary.Reviewer, saved.Attempts[1].Reviewer);
        Assert.Equal(card.Author, saved.Author);
        var close = $"{Workflow.Cycle(card.Cycle.Id)}/close";
        var closed = await (await api.SignIn("teacher").PostAsJsonAsync(close, new CloseInput(card.Cycle.Version)))
            .ReadAsync<Cycle>();
        Assert.Equal(2, closed.Counts.ReviewsCompleted);
        Assert.Equal(1, closed.Counts.Confirmed);
    }

    [Fact]
    public async Task ReplacementRequiresTeacherActiveCandidateReasonAndOpenStage()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var teacher = api.SignIn("teacher");
        var draft = await teacher.AssignAsync(await teacher.CreateAsync(), database);
        var orbit = draft.Entries.Single(e => e.Team.Name == "Орбита");
        var vector = draft.Entries.Single(e => e.Team.Name == "Вектор");
        var input = new ReplacementInput(orbit.Version, AssignmentRole.Reviewer, vector.Coordinator.Id, "Замена");
        Assert.Equal(HttpStatusCode.Conflict, (await ReplaceAsync(teacher, orbit.Id, input)).StatusCode);
        var start = $"{Workflow.Cycle(draft.Cycle.Id)}/start";
        await (await teacher.PostAsJsonAsync(start, new StartInput(draft.Cycle.Version))).ReadAsync<Cycle>();
        foreach (var name in new[] { "mila", "oleg", "vera" })
            Assert.Equal(HttpStatusCode.Forbidden, (await ReplaceAsync(api.SignIn(name), orbit.Id, input)).StatusCode);
        api.SignIn("teacher");
        foreach (var invalid in new[]
        {
            input with { Reason = "   " }, input with { Reason = new string('я', 2001) },
            input with { UserId = orbit.Reviewer!.Id }, input with { UserId = orbit.Coordinator.Id },
            input with { Role = AssignmentRole.Coordinator }
        })
            Assert.Equal(HttpStatusCode.BadRequest, (await ReplaceAsync(teacher, orbit.Id, invalid)).StatusCode);
        await using var db = database.Open();
        await db.Users.Where(u => u.Id == input.UserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.Active, false));
        Assert.Equal(HttpStatusCode.BadRequest, (await ReplaceAsync(teacher, orbit.Id, input)).StatusCode);
        await db.ReviewCycles.ExecuteUpdateAsync(s => s.SetProperty(c => c.SubmissionDueAt, DateTimeOffset.UtcNow));
        var expired = await ReplaceAsync(teacher, orbit.Id, input);
        Assert.Contains("DEADLINE_EXPIRED", await expired.Content.ReadAsStringAsync());
        var current = await (await teacher.GetAsync(Submission.Card(orbit.Id))).ReadAsync<Entry>();
        Assert.DoesNotContain(AllowedAction.ReplaceAssignment, current.Summary.AllowedActions);
        Assert.Equal(orbit.Version, current.Summary.Version);
        Assert.Empty(current.Replacements);
    }

    [Fact]
    public async Task ConcurrentReviewerReplacementsLeaveOneActiveAssignment()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var teacher = api.SignIn("teacher");
        var cycle = await teacher.StartAsync(database);
        var orbit = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var vector = cycle.Entries.Single(e => e.Team.Name == "Вектор");
        var input = new ReplacementInput(orbit.Version, AssignmentRole.Reviewer, vector.Coordinator.Id, "Замена");
        var results = await Task.WhenAll(ReplaceAsync(teacher, orbit.Id, input), ReplaceAsync(teacher, orbit.Id, input));
        var winner = await Assert.Single(results, r => r.IsSuccessStatusCode).ReadAsync<Entry>();
        var stale = Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Contains("VERSION_CONFLICT", await stale.Content.ReadAsStringAsync());
        Assert.Single(winner.Replacements);
        await using var db = database.Open();
        var active = await db.ReviewerAssignments.SingleAsync(a => a.ReviewEntryId == orbit.Id && a.EndedAt == null);
        Assert.Equal(input.UserId, active.ReviewerId);
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "replaceAssignment"));
    }

    [Fact]
    public async Task ConcurrentReviewerReplacementNeverAttributesOldDecisionToNewReviewer()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        var attempt = await api.SubmitCorrectionAsync(card);
        var vector = (await database.AssignmentsAsync()).Entries[1];
        using var previous = new HttpClient { BaseAddress = api.Client.BaseAddress };
        previous.DefaultRequestHeaders.Authorization = api.SignIn("vera").DefaultRequestHeaders.Authorization;
        var input = new ReplacementInput(card.Entry.Version, AssignmentRole.Reviewer, vector.CoordinatorId, "Замена");
        var confirm = $"{Corrections.Attempt(card.Remark.Id, attempt.Id)}/confirm";
        var decision = new ConfirmAttemptInput(attempt.Version);
        var responses = await Task.WhenAll(ReplaceAsync(api.SignIn("teacher"), card.Entry.Id, input),
            previous.PostAsJsonAsync(confirm, decision));
        var changed = await responses[0].ReadAsync<Entry>();
        var before = responses[1].StatusCode == HttpStatusCode.OK;
        if (!before)
        {
            Assert.Equal(HttpStatusCode.NotFound, responses[1].StatusCode);
            await (await api.SignIn("ivan").PostAsJsonAsync(confirm, decision)).ReadAsync<RemarkCard>();
        }
        var saved = await (await api.SignIn("teacher").GetAsync(Remarks.Card(card.Remark.Id))).ReadAsync<RemarkCard>();
        var completed = Assert.Single(saved.Attempts);
        Assert.Equal(before ? card.Entry.Reviewer : changed.Summary.Reviewer, completed.Reviewer);
        Assert.Equal(before, completed.DecidedAt <= changed.Replacements[0].EndedAt);
        Assert.Equal(attempt.Version + 1, saved.Version);
    }

    private static Task<HttpResponseMessage> ReplaceAsync(HttpClient client, Guid entryId, ReplacementInput input) =>
        client.PostAsJsonAsync($"{Submission.Card(entryId)}/replacements", input, Workflow.Json);
}
