using Application.DTO.Courses;

namespace Application.DTO.Entries;

public sealed record WorkVersionInfo(Guid Id, int Number, string Filename, int SizeBytes, string MediaType,
    DateTimeOffset SubmittedAt, UserInfo Author, bool IsReviewVersion);
