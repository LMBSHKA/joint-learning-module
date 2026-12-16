using Application.DTO.Courses;

namespace Application.DTO.Remarks;

public sealed record WithdrawalInfo(UserInfo Teacher, string Reason, DateTimeOffset CreatedAt);
