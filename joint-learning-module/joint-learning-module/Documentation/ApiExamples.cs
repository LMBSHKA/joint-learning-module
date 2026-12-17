using Application.DTO.Artifacts;
using Application.DTO.Auth;
using Application.DTO.Courses;
using Application.DTO.Cycles;
using Application.DTO.Entries;
using Application.DTO.Remarks;
using Application.DTO.Teams;
using Application.Enums;
using Data.Seeding;
using Models.Entities;
using Models.Enums;
using Review.Api.DTO;

namespace Review.Api.Documentation;

internal static class ApiExamples
{
    private static Guid Id(int number) => Guid.Parse($"00000000-0000-4000-8000-{number:D12}");
    internal static readonly Guid CycleId = Id(4);
    internal static readonly Guid RemarkId = Id(18);

    internal static IReadOnlyDictionary<string, OperationExample> Build()
    {
        var teacher = new UserInfo(Id(1), "Анна Петрова");
        var course = new CourseInfo(Id(2), "Совместное обучение", "Asia/Yekaterinburg", "Осенний семестр");
        var assignment = new AssignmentRef(DemoData.AssignmentId, "Анализ результатов опроса", "03");
        var orbit = new TeamInfo(Id(5), "Орбита");
        var vector = new TeamInfo(Id(6), "Вектор");
        var mila = new UserInfo(Id(7), "Мила Юдина");
        var oleg = new UserInfo(Id(8), "Олег Ким");
        var ivan = new UserInfo(Id(9), "Иван Орлов");
        var vera = new UserInfo(Id(10), "Вера Смирнова");
        var due = new DateTimeOffset(2030, 10, 12, 13, 0, 0, TimeSpan.Zero);
        var deadlines = new Deadlines(due, due.AddDays(3), due.AddDays(7));
        const string title = "Обоснованность выводов";
        const string reason = "Взаимная проверка";
        var draft = new Settings(new CycleRef(CycleId, CycleState.Draft, 1), course, assignment, deadlines,
            [new Criterion(Id(11), 1, title, null)], [],
            [AllowedAction.EditSettings, AllowedAction.EditEntries, AllowedAction.CheckReadiness]);
        var updated = draft with
        {
            Cycle = draft.Cycle with { Version = 2 },
            Criteria = [new Criterion(Id(12), 1, title, "Сопоставить результаты с выводами")]
        };
        var configured = updated with
        {
            Cycle = draft.Cycle with { Version = 3 },
            Entries =
            [
                new EntrySummary(Id(13), 1, orbit, mila, vera, vector, reason, [Role.Teacher],
                    null, null, ReviewState.NotStarted, 0, false, null, []),
                new EntrySummary(Id(14), 1, vector, ivan, oleg, orbit, reason, [Role.Teacher],
                    null, null, ReviewState.NotStarted, 0, false, null, [])
            ]
        };
        var started = new Cycle(CycleId, CycleState.Submission, 4, course, assignment, deadlines,
            configured.Criteria, configured.Entries.Select(e => e with
            {
                AllowedActions = [AllowedAction.ViewEntry, AllowedAction.ReplaceAssignment, AllowedAction.AddException]
            }).ToArray(), new Counts(2), due, [], []);
        var ownEntry = started.Entries[0] with
        {
            AssignmentReason = null,
            Roles = [Role.Member, Role.Coordinator],
            AllowedActions = [AllowedAction.ViewEntry, AllowedAction.UploadFile]
        };

        var submitted = new Entry(ownEntry with { Version = 2, LatestVersionNumber = 1,
                AllowedActions = [AllowedAction.ViewEntry, AllowedAction.ViewPdf] },
            new CycleRef(CycleId, CycleState.Submission, 4), assignment, deadlines,
            [new WorkVersionInfo(Id(16), 1, "report.pdf", 245760, Artifact.PdfMediaType,
                due.AddDays(-1), mila, false)], [], []);

        var review = started with
        {
            State = CycleState.Review,
            Version = 5,
            Counts = new Counts(2, 2),
            NextDueAt = deadlines.ReviewDueAt,
            AllowedActions = [AllowedAction.CheckReadiness, AllowedAction.ExtendDeadline, AllowedAction.Cancel],
            Entries = started.Entries.Select((entry, index) => entry with
            {
                Version = 3,
                LatestVersionNumber = 1,
                ReviewVersionId = Id(16 + index),
                ReviewState = ReviewState.Open,
                AllowedActions = [AllowedAction.ViewEntry, AllowedAction.ViewPdf, AllowedAction.ReplaceAssignment,
                    AllowedAction.AddException]
            }).ToArray()
        };

        var skip = new AddExceptionInput(6, IssueTarget.Review, Id(13), "Без работы проверка невозможна.");
        var skipped = new Readiness(new CycleRef(CycleId, CycleState.Review, skip.ExpectedVersion + 1),
            Transition.OpenRework, true, [], new Counts(2, 1, 1, Exceptions: 2),
            [
                new CycleException(IssueTarget.Work, skip.TargetId, orbit, "Команда не сдала PDF.", due,
                    skip.TargetId, null),
                new CycleException(skip.TargetType, skip.TargetId, orbit, skip.Reason, deadlines.ReviewDueAt,
                    skip.TargetId, null)
            ], [], [AllowedAction.OpenRework]);
        var extension = new ExtendDeadlineInput(review.Version, deadlines.ReviewDueAt.AddDays(1),
            "На консультации разобрали дополнительные критерии.");
        var extended = review with
        {
            Version = review.Version + 1,
            Deadlines = deadlines with { ReviewDueAt = extension.DueAt },
            NextDueAt = extension.DueAt,
            Extensions = [new DeadlineExtension(review.Version + 1, review.State, deadlines.ReviewDueAt,
                extension.DueAt, teacher, extension.Reason, deadlines.ReviewDueAt.AddHours(1))]
        };
        var assigned = review.Entries[0] with
        {
            Roles = [Role.Reviewer],
            AssignmentReason = null,
            AllowedActions = [AllowedAction.ViewEntry, AllowedAction.ViewPdf,
                AllowedAction.ViewReview, AllowedAction.CompleteReview, AllowedAction.PublishRemark]
        };
        var card = new Application.DTO.Entries.Review(assigned, new CycleRef(CycleId, review.State, review.Version),
            deadlines, review.Criteria, submitted.Versions[0] with { IsReviewVersion = true }, [], null, null);
        var publication = new PublishRemarkInput(assigned.Version, review.Criteria[0].Id,
            "Не указано число участников опроса.", "Без размера выборки нельзя оценить выводы.");
        var remark = new RemarkCard(new RemarkSummary(RemarkId, 1, RemarkState.New, review.Criteria[0],
                publication.Problem, null, null, false, false), 1, assigned with { Version = 4, RemarkCount = 1 },
            card.Cycle, card.ReviewVersion.Id, vera, publication.Justification, due.AddHours(12), [], null, null, null,
            null, [], [], [],
            [AllowedAction.ClarifyRemark]);
        var clarification = new ClarificationInput(remark.Version, "Укажите размер выборки рядом с таблицей на странице 2.");
        var clarified = remark with
        {
            Version = 2,
            Clarifications = [new Clarification(Id(19), vera, clarification.Text, due.AddHours(13))]
        };
        var acceptance = new AcceptRemarkInput(clarified.Version, oleg.Id, due.AddDays(6));
        var objection = new DisputeInput(clarified.Version, "Размер выборки указан в приложении на странице 5.");
        var disputed = clarified with
        {
            Version = 3,
            Entry = clarified.Entry with
            {
                Roles = [Role.Member, Role.Coordinator],
                AllowedActions = [AllowedAction.ViewEntry, AllowedAction.ViewPdf]
            },
            Remark = clarified.Remark with { State = RemarkState.Disputed },
            Dispute = new DisputeInfo(mila, objection.Reason, due.AddHours(14)),
            AllowedActions = []
        };
        var resolution = new ResolveInput(disputed.Version, DisputeDecision.Reject, "Сведения есть в приложении.");
        var resolved = disputed with
        {
            Version = disputed.Version + 1,
            Entry = disputed.Entry with
            {
                Roles = [Role.Teacher], AssignmentReason = reason,
                AllowedActions = [AllowedAction.ViewEntry, AllowedAction.ViewPdf, AllowedAction.ReplaceAssignment,
                    AllowedAction.AddException]
            },
            Remark = disputed.Remark with { State = RemarkState.Rejected },
            Resolution = new ResolutionInfo(resolution.Decision, teacher, resolution.Reason, due.AddHours(16), null, null)
        };
        var accepted = disputed with
        {
            Dispute = null,
            Remark = clarified.Remark with
            {
                State = RemarkState.Accepted, Assignee = oleg, DueAt = acceptance.DueAt, TaskActive = true
            },
            Task = new RemarkTaskInfo(Id(20), oleg, acceptance.DueAt, due.AddHours(15), false,
                mila.Id, oleg, acceptance.DueAt, true)
        };
        var completed = card with
        {
            Entry = assigned with
            {
                Version = 4,
                ReviewState = ReviewState.CompletedWithoutRemarks,
                ReviewCompletedBy = vera,
                AllowedActions = [AllowedAction.ViewEntry, AllowedAction.ViewPdf, AllowedAction.ViewReview]
            },
            CompletedAt = due.AddDays(1),
            NoRemarks = true
        };
        var rework = review with
        {
            Version = 6,
            State = CycleState.Rework,
            Counts = new Counts(2, 2, 2),
            Entries = review.Entries.Select(e => e with
            {
                Version = 4,
                ReviewState = ReviewState.CompletedWithoutRemarks,
                ReviewCompletedBy = e.Reviewer,
                AllowedActions = [AllowedAction.ViewEntry, AllowedAction.ViewPdf, AllowedAction.ReplaceAssignment]
            }).ToArray(),
            NextDueAt = deadlines.ReworkDueAt,
            AllowedActions = [AllowedAction.CheckReadiness, AllowedAction.ExtendDeadline, AllowedAction.ViewResult,
                AllowedAction.Cancel]
        };
        var revised = new Entry(accepted.Entry with
            {
                Version = 6,
                LatestVersionNumber = 2,
                ReviewState = ReviewState.Completed,
                ReviewCompletedBy = vera,
                AllowedActions = [AllowedAction.ViewEntry, AllowedAction.ViewPdf, AllowedAction.UploadFile]
            },
            new CycleRef(CycleId, rework.State, rework.Version), assignment, deadlines,
            [new WorkVersionInfo(Id(21), 2, "report-v2.pdf", 248012, Artifact.PdfMediaType,
                due.AddDays(4), mila, false), card.ReviewVersion], [accepted.Remark], []);
        var replacement = new ReplacementInput(revised.Summary.Version, AssignmentRole.Reviewer, ivan.Id,
            "Вера не сможет проверить исправления.");
        var replaced = revised with
        {
            Summary = revised.Summary with
            {
                Version = revised.Summary.Version + 1, Reviewer = ivan, Roles = [Role.Teacher],
                AssignmentReason = replacement.Reason,
                AllowedActions = [AllowedAction.ViewEntry, AllowedAction.ViewPdf, AllowedAction.ReplaceAssignment]
            },
            Replacements = [new ReplacementInfo(revised.Summary.Version + 1, replacement.Role, vera, ivan,
                teacher, due.AddDays(5), replacement.Reason)]
        };
        var reassignment = new ReassignInput(accepted.Version, "Олег занят проверкой другой работы.",
            mila.Id, deadlines.ReworkDueAt);
        var reassigned = accepted with
        {
            Cycle = revised.Cycle,
            Entry = revised.Summary with { Roles = [Role.Member, Role.Coordinator, Role.Assignee] },
            Version = accepted.Version + 1,
            Remark = accepted.Remark with { Assignee = mila, DueAt = deadlines.ReworkDueAt },
            Task = accepted.Task! with { Assignee = mila, DueAt = deadlines.ReworkDueAt },
            TaskChanges = [new TaskChange(accepted.Version + 1, mila, reassignment.Reason, oleg, mila,
                acceptance.DueAt, deadlines.ReworkDueAt, due.AddDays(5))],
            AvailableVersions = [revised.Versions[0]],
            AllowedActions = [AllowedAction.GetAssignees, AllowedAction.ReassignTask, AllowedAction.SubmitAttempt]
        };
        var correction = accepted with
        {
            Cycle = revised.Cycle,
            Entry = revised.Summary with
            {
                Roles = [Role.Member, Role.Assignee],
                AllowedActions = [AllowedAction.ViewEntry, AllowedAction.ViewPdf]
            },
            AvailableVersions = [revised.Versions[0]],
            AllowedActions = [AllowedAction.SubmitAttempt]
        };
        var attempt = new SubmitAttemptInput(correction.Version, correction.AvailableVersions[0].Id,
            "Страница 2, подпись к таблице 1");
        var sendBack = new ReturnAttemptInput(correction.Version + 1, "Укажите строку, где добавлен размер выборки.");
        var returned = correction with
        {
            Version = correction.Version + 2,
            Entry = correction.Entry with
            {
                Roles = [Role.Reviewer],
                AllowedActions = [AllowedAction.ViewEntry, AllowedAction.ViewPdf, AllowedAction.ViewReview]
            },
            AvailableVersions = [],
            Attempts = [new AttemptInfo(Id(22), 1, attempt.WorkVersionId, 2, attempt.Location, oleg,
                due.AddDays(5), AttemptState.Returned, vera, due.AddDays(5).AddHours(1), sendBack.Reason)],
            AllowedActions = [AllowedAction.ClarifyRemark]
        };
        var withdrawal = new WithdrawInput(returned.Version, "Размер выборки уже указан в приложении.");
        var withdrawn = returned with
        {
            Version = returned.Version + 1,
            Entry = returned.Entry with
            {
                Roles = [Role.Teacher], AssignmentReason = reason,
                AllowedActions = [AllowedAction.ViewEntry, AllowedAction.ViewPdf, AllowedAction.ReplaceAssignment]
            },
            Remark = returned.Remark with { State = RemarkState.Rejected, TaskActive = false },
            Task = returned.Task! with { IsActive = false },
            Withdrawal = new WithdrawalInfo(teacher, withdrawal.Reason, due.AddDays(5).AddHours(2)),
            AllowedActions = []
        };
        var confirmed = returned with
        {
            Version = returned.Version + 2,
            Remark = correction.Remark with { State = RemarkState.Confirmed, TaskActive = false },
            Task = returned.Task! with { IsActive = false },
            Attempts = [.. returned.Attempts, new AttemptInfo(Id(23), 2, attempt.WorkVersionId, 2,
                "Страница 2, последняя строка под таблицей 1", oleg, due.AddDays(5).AddHours(2),
                AttemptState.Confirmed, vera, due.AddDays(5).AddHours(3), null)],
            AllowedActions = []
        };
        var closed = rework with
        {
            Version = 7,
            State = CycleState.Completed,
            Counts = new Counts(2, 2, 2, 1, 0, 1),
            Entries = rework.Entries.Select((e, index) => e with
            {
                Version = index == 0 ? revised.Summary.Version : e.Version,
                LatestVersionNumber = index == 0 ? 2 : 1,
                RemarkCount = index == 0 ? 1 : 0,
                ReviewState = index == 0 ? ReviewState.Completed : e.ReviewState,
                AllowedActions = [AllowedAction.ViewEntry, AllowedAction.ViewPdf]
            }).ToArray(),
            NextDueAt = null,
            AllowedActions = [AllowedAction.ViewResult]
        };

        var open = new OpenRemark(RemarkId, returned.Version, returned.Entry.Id, orbit, returned.Remark.Number,
            returned.Remark.State, returned.Remark.Problem);
        var exceptional = closed with
        {
            State = CycleState.CompletedWithExceptions,
            Counts = new Counts(2, 2, 2, 1, Exceptions: 1)
        };
        var closeInput = new CloseWithExceptionsInput(rework.Version,
            [new RemarkExceptionInput(open.RemarkId, open.Version, "Команда не успела повторно предъявить исправление.")]);
        var cancellation = new CancelInput(rework.Version, "Задание снято с курса.");
        var cancelled = exceptional with { State = CycleState.Cancelled };
        var cancelledAt = due.AddDays(6);
        var excluded = new CycleException(IssueTarget.Remark, open.RemarkId, orbit, cancellation.Reason,
            cancelledAt, open.EntryId, open.Number);
        var queue = new CycleQueue(revised.Cycle, deadlines, rework.NextDueAt,
        [
            new QueueEntry(rework.Entries[1], due.AddDays(1), true, []),
            new QueueEntry(rework.Entries[0] with { Version = 5, ReviewState = ReviewState.Completed, RemarkCount = 1 },
                due.AddDays(2), false, [accepted.Remark with { IsOverdue = true }])
        ]);
        var history = new CycleHistory(revised.Cycle,
        [
            new HistoryItem(Id(19), due.AddHours(13), vera, "clarifyRemark", assigned.Id, orbit, RemarkId, 1,
                null, null, null) { Text = clarification.Text },
            new HistoryItem(Id(31), due.AddHours(15), mila, "acceptRemark", assigned.Id, orbit, RemarkId, 1,
                "new", "accepted", null) { CurrentUser = oleg, DueAt = acceptance.DueAt },
            new HistoryItem(Id(32), due.AddDays(5), mila, "reassignTask", assigned.Id, orbit, RemarkId, 1,
                null, null, reassignment.Reason)
            {
                PreviousUser = oleg, CurrentUser = mila, PreviousDueAt = acceptance.DueAt, DueAt = reassignment.DueAt
            }
        ]);
        var notifications = new CycleNotifications(revised.Cycle,
        [
            new Notification(Id(36), due.AddDays(3), teacher, "openRework", "Открыта доработка.",
                NotificationTarget.Cycle, null, null, null, null, null, null, null),
            new Notification(Id(35), due.AddDays(2), vera, "completeReview", "Рецензия завершена с замечаниями.",
                NotificationTarget.Entry, assigned.Id, orbit, null, null, card.ReviewVersion.Id, null, null),
            new Notification(Id(31), due.AddHours(15), mila, "acceptRemark", "Вам поручено исправление по замечанию №1.",
                NotificationTarget.Remark, assigned.Id, orbit, RemarkId, 1, null, null, acceptance.DueAt),
            new Notification(Id(34), due.AddDays(-1), mila, "submitVersion", "Команда «Орбита» сдала версию 1.",
                NotificationTarget.Entry, assigned.Id, orbit, null, null, card.ReviewVersion.Id, null, null)
        ]);
        var credentials = new LoginInput("student@example.org", "replace-this-password");
        var access = new AuthResponse("Bearer", "header.payload.signature", due);
        return new Dictionary<string, OperationExample>
        {
            ["register"] = new(access, new RegisterInput(credentials.Email, credentials.Password, "Мария Иванова")),
            ["login"] = new(access, credentials),
            ["refresh"] = new(access),
            ["getMe"] = new(new Me(teacher, [new CourseAccess(course, CourseRole.Teacher, [])])),
            ["getAssignment"] = new(new AssignmentCard(assignment, course, "Командный отчёт в PDF",
                "Анализ ответов и выводы команды", [vector, orbit], null, [AllowedAction.CreateCycle])),
            ["getMyCycles"] = new(new MyCycles(course, [], [assignment])),
            ["getCycle"] = new(started with { Entries = [ownEntry], Counts = new Counts(1) }),
            ["getCycleQueue"] = new(queue),
            ["getCycleHistory"] = new(history),
            ["getCycleNotifications"] = new(notifications),
            ["getTeamOptions"] = new(new TeamOptions([vector, orbit],
                [new(mila, orbit, true, null), new(oleg, orbit, true, null)],
                [
                    new(mila, orbit, false, "AUTHOR_TEAM"), new(oleg, orbit, false, "AUTHOR_TEAM"),
                    new(ivan, vector, true, null), new(vera, vector, true, null)
                ])),
            ["createCycle"] = new(draft, new SettingsInput(deadlines, [new(1, title)])),
            ["getSettings"] = new(draft),
            ["updateSettings"] = new(updated, new UpdateSettings(1, deadlines,
                [new(1, title, updated.Criteria[0].Description)])),
            ["replaceEntries"] = new(configured, new UpdateEntries(2,
                [new(orbit.Id, mila.Id, vera.Id, reason), new(vector.Id, ivan.Id, oleg.Id, reason)])),
            ["checkReadiness"] = new(new Readiness(revised.Cycle, Transition.CloseWithExceptions, true, [],
                new Counts(2, 2, 2, 1, 1), [], [open], [AllowedAction.CloseWithExceptions])),
            ["startCycle"] = new(started with
            {
                AllowedActions = [AllowedAction.CheckReadiness, AllowedAction.ExtendDeadline, AllowedAction.Cancel]
            }, new StartInput(3)),
            ["extendDeadline"] = new(extended, extension),
            ["addException"] = new(skipped, skip),
            ["openReview"] = new(review, new OpenReviewInput(4)),
            ["getReview"] = new(card),
            ["publishRemark"] = new(remark, publication),
            ["getRemark"] = new(correction),
            ["returnAttempt"] = new(returned, sendBack),
            ["confirmAttempt"] = new(confirmed, new ConfirmAttemptInput(returned.Version + 1)),
            ["submitAttempt"] = new(new SubmittedAttempt(Id(22), RemarkId, correction.Version + 1,
                attempt.WorkVersionId, attempt.Location, due.AddDays(5)), attempt),
            ["clarifyRemark"] = new(clarified, clarification),
            ["disputeRemark"] = new(disputed, objection),
            ["resolveDispute"] = new(resolved, resolution),
            ["getAssignees"] = new(new AssigneeOptions(RemarkId, clarified.Version, [mila, oleg], deadlines.ReworkDueAt)),
            ["acceptRemark"] = new(accepted, acceptance),
            ["reassignTask"] = new(reassigned, reassignment),
            ["withdrawRemark"] = new(withdrawn, withdrawal),
            ["completeReview"] = new(completed, new CompleteReviewInput(assigned.Version)),
            ["openRework"] = new(rework, new OpenReworkInput(review.Version)),
            ["closeCycle"] = new(closed, new CloseInput(rework.Version)),
            ["closeWithExceptions"] = new(exceptional, closeInput),
            ["cancelCycle"] = new(cancelled, cancellation),
            ["getCycleResult"] = new(new CycleResult(new CycleRef(CycleId, cancelled.State, cancelled.Version),
                assignment, cancelled.Counts, cancelled.Entries, [excluded], cancelledAt, cancellation.Reason, [])),
            ["getEntry"] = new(revised),
            ["replaceAssignment"] = new(replaced, replacement),
            ["submitVersion"] = new(submitted, new SubmitVersionInput(1, Id(15))),
            ["getArtifact"] = new(new ArtifactInfo(Id(15), "report.pdf", 245760,
                Artifact.PdfMediaType, ArtifactState.Ready, null)),
            ["uploadArtifact"] = new(new ArtifactInfo(Id(15), "report.pdf", 245760,
                Artifact.PdfMediaType, ArtifactState.Checking, null))
        };
    }

    internal static ApiError Validation(string? operation)
    {
        var field = operation switch
        {
            "register" or "login" => "email",
            "createCycle" or "updateSettings" => "criteria[0].title",
            "replaceEntries" => "entries[0].reviewerId",
            "replaceAssignment" => "userId",
            "extendDeadline" => "dueAt",
            "addException" or "cancelCycle" => "reason",
            "closeWithExceptions" => "exceptions[0].reason",
            "getAssignment" => "assignmentId",
            "getCycleQueue" => "state",
            "getCycleHistory" => "remarkId",
            "getMyCycles" or "getTeamOptions" => "courseId",
            "checkReadiness" => "action",
            "startCycle" or "openReview" or "completeReview" or "openRework" or "closeCycle" => "expectedVersion",
            "getEntry" or "getReview" => "entryId",
            "publishRemark" => "problem",
            "getRemark" => "remarkId",
            "clarifyRemark" => "text",
            "disputeRemark" => "reason",
            "resolveDispute" => "reason",
            "getAssignees" => "remarkId",
            "acceptRemark" => "assigneeId",
            "reassignTask" => "dueAt",
            "withdrawRemark" => "reason",
            "submitAttempt" => "workVersionId",
            "confirmAttempt" => "expectedVersion",
            "returnAttempt" => "reason",
            "getVersionFile" => "versionId",
            "submitVersion" => "artifactId",
            "getArtifact" => "artifactId",
            "uploadArtifact" => "file",
            "getSettings" or "getCycle" or "getCycleResult" or "getCycleNotifications" => "cycleId",
            _ => "body"
        };
        return new ApiError("VALIDATION_ERROR", "Проверьте значения полей.", "0HNC:0001")
        {
            Errors = new() { [field] = ["Укажите корректное значение."] }
        };
    }
}
