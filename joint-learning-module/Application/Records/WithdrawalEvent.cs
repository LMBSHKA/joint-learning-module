namespace Application.Records;

internal sealed record WithdrawalEvent(int Version, string TeacherName, Guid TaskId);
