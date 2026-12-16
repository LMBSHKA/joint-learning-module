using Models.Enums;

namespace Application.Records;

internal sealed record DeadlineEvent(int Version, CycleState Stage, DateTimeOffset PreviousDueAt,
    DateTimeOffset DueAt, string TeacherName);
