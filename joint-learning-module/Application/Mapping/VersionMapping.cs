using Application.DTO.Courses;
using Application.DTO.Entries;
using Models.Entities;

namespace Application.Mapping;

internal static class VersionMapping
{
    internal static WorkVersionInfo ToInfo(this WorkVersion version, Guid? reviewVersionId) =>
        new(version.Id, version.Number, version.Artifact.Filename, version.Artifact.SizeBytes,
            version.Artifact.MediaType, version.SubmittedAt, new UserInfo(version.AuthorId, version.Author.DisplayName),
            version.Id == reviewVersionId);
}
