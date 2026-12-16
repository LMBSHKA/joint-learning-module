using Application.DTO.Artifacts;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Interfaces.Storage;
using Application.Validation;
using Models.Entities;
using Models.Enums;
using Models.Exceptions;

namespace Application.Services.Artifacts;

public sealed class ArtifactService(
    IUnitOfWork unitOfWork,
    ICourseAccessService access,
    IPdfStore store,
    IAuditTrail audit,
    TimeProvider clock) : IArtifactService
{
    public async Task<ArtifactInfo> UploadAsync(Guid entryId, Stream stream, string name, string mediaType,
        long length, CancellationToken ct)
    {
        var entry = await RequireCoordinatorAsync(entryId, ct);
        var filename = Path.GetFileName(name.Replace('\\', '/')).Trim();
        if (length > Artifact.MaxSize)
            throw DomainException.FileTooLarge();
        if (length == 0)
            throw DomainException.Invalid(new() { ["file"] = ["Выберите непустой файл."] });
        if (!InputText.IsValid(filename, 200))
            throw DomainException.Invalid(new() { ["file"] = ["Укажите имя файла от 1 до 200 символов."] });
        if (!Artifact.PdfMediaType.Equals(mediaType, StringComparison.OrdinalIgnoreCase)
            || !filename.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
            || filename.Any(char.IsControl))
            throw DomainException.UnsupportedFile();

        var saved = await store.SaveAsync(stream, ct);
        try
        {
            if (saved.SizeBytes != length)
                throw DomainException.Invalid(new() { ["file"] = ["Повторите загрузку файла."] });

            // Recheck the assignment and deadline after copying the bytes.
            await RequireCoordinatorAsync(entryId, ct);
            var artifact = new Artifact
            {
                CourseId = entry.Cycle.CourseId,
                OwnerId = entry.CoordinatorId,
                ReviewEntryId = entry.Id,
                Filename = filename,
                ObjectKey = saved.Key.ToString("N"),
                Sha256 = saved.Sha256,
                SizeBytes = saved.SizeBytes,
                CreatedAt = clock.GetUtcNow()
            };
            unitOfWork.Artifacts.Add(artifact);
            audit.Record(artifact.CourseId, artifact.OwnerId, "artifact", artifact.Id, "uploadFile",
                new { entryId, artifact.SizeBytes, artifact.Filename }, toState: "checking");
            await unitOfWork.SaveChangesAsync(ct);
            return new ArtifactInfo(artifact.Id, filename, artifact.SizeBytes, artifact.MediaType, artifact.State, null);
        }
        catch
        {
            store.Delete(saved.Key);
            throw;
        }
    }

    private async Task<ReviewEntry> RequireCoordinatorAsync(Guid entryId, CancellationToken ct)
    {
        var actor = access.Current;
        var entry = await unitOfWork.ReviewEntries.FindWithCycleAsync(entryId, ct)
            ?? throw DomainException.NotFound();
        var member = await access.RequireAsync(entry.Cycle.CourseId, ct);
        if (entry.CoordinatorId != actor.Id ||
            !await unitOfWork.TeamMemberships.IsActiveAsync(actor.Id, entry.TeamId, member.CourseId, ct))
            throw DomainException.Forbidden();
        if (entry.Cycle.State != CycleState.Submission || member.Course.ClosedAt != null)
            throw DomainException.Blocked();
        if (clock.GetUtcNow() >= entry.Cycle.SubmissionDueAt)
            throw new DomainException("DEADLINE_EXPIRED", "Срок сдачи истёк.");
        return entry;
    }
}
