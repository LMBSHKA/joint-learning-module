using Application.DTO.Courses;

namespace Application.DTO.Remarks;

public sealed record DisputeInfo(UserInfo Author, string Reason, DateTimeOffset CreatedAt);
