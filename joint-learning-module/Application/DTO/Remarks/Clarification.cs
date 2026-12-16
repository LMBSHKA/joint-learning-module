using Application.DTO.Courses;

namespace Application.DTO.Remarks;

public sealed record Clarification(Guid Id, UserInfo Author, string Text, DateTimeOffset CreatedAt);
