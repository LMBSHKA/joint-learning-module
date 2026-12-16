namespace Application.DTO.Cycles;

public sealed record Counts(int Teams, int Submitted = 0, int ReviewsCompleted = 0, int Remarks = 0,
    int Open = 0, int Confirmed = 0, int Rejected = 0, int Exceptions = 0);
