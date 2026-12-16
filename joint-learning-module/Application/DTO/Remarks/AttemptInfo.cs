using Application.DTO.Courses;
using Models.Enums;

namespace Application.DTO.Remarks;

public sealed record AttemptInfo(Guid Id, int Number, Guid WorkVersionId, int VersionNumber, string Location,
    UserInfo Author, DateTimeOffset SubmittedAt, AttemptState State, UserInfo? Reviewer, DateTimeOffset? DecidedAt,
    string? ReturnReason);
