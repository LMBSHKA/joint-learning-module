using Application.DTO.Artifacts;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Interfaces.Storage;
using Application.Rules;
using Application.Validation;
using Models.Entities;
using Models.Enums;
using Models.Exceptions;

namespace Application.Services.Artifacts;

public sealed class ArtifactService(
    IUnitOfWork unitOfWork,
    ICourseAccessService access,
    IPdfStore store,
    IPdfInspector inspector,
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

            // Recheck under the same lock as the teacher's transition after copying the bytes.
            await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
            await unitOfWork.ReviewCycles.LockAsync(entry.CycleId, ct);
            entry = await RequireCoordinatorAsync(entryId, ct);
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
            await transaction.CommitAsync(ct);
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
        var (entry, member) = await RequireOwnerAsync(entryId, ct);
        var hasVersions = await unitOfWork.WorkVersions.AnyForEntryAsync(entryId, ct);
        SubmissionRules.RequireOpen(entry, member.Course, hasVersions, clock.GetUtcNow());
        return entry;
    }

    private async Task<(ReviewEntry, CourseMembership)> RequireOwnerAsync(Guid entryId, CancellationToken ct)
    {
        var actor = access.Current;
        var entry = await unitOfWork.ReviewEntries.FindWithCycleAsync(entryId, ct)
            ?? throw DomainException.NotFound();
        var member = await access.RequireAsync(entry.Cycle.CourseId, ct);
        if (entry.CoordinatorId != actor.Id ||
            !await unitOfWork.TeamMemberships.IsActiveAsync(actor.Id, entry.TeamId, member.CourseId, ct))
            throw DomainException.Forbidden();
        return (entry, member);
    }

    public async Task<ArtifactInfo> GetAsync(Guid artifactId, CancellationToken ct)
    {
        var artifact = await unitOfWork.Artifacts.GetByIdAsync(artifactId, ct);
        if (artifact == null || artifact.OwnerId != access.Current.Id || artifact.DeletedAt != null)
            throw DomainException.NotFound();
        var (entry, _) = await RequireOwnerAsync(artifact.ReviewEntryId, ct);
        if (entry.Cycle.CourseId != artifact.CourseId)
            throw DomainException.NotFound();

        // A status request also resumes an interrupted or temporarily failed check.
        if (entry.Cycle.ClosedAt == null && artifact.State is ArtifactState.Checking or ArtifactState.Failed)
        {
            var result = await inspector.InspectAsync(artifact, ct);
            if (result != artifact.State)
            {
                if (await SaveInspectionAsync(artifact, result, ct))
                    artifact.State = result;
                else
                {
                    await RequireOwnerAsync(artifact.ReviewEntryId, ct);
                    artifact = await unitOfWork.Artifacts.GetByIdAsync(artifactId, ct)
                        ?? throw DomainException.NotFound();
                    if (artifact.DeletedAt != null || artifact.OwnerId != access.Current.Id)
                        throw DomainException.NotFound();
                }
            }
        }
        var errorCode = artifact.State switch
        {
            ArtifactState.Quarantined => "FILE_QUARANTINED",
            ArtifactState.Failed => "TEMPORARY_FAILURE",
            _ => null
        };
        return new ArtifactInfo(artifact.Id, artifact.Filename, artifact.SizeBytes, artifact.MediaType,
            artifact.State, errorCode);
    }

    private async Task<bool> SaveInspectionAsync(Artifact artifact, ArtifactState result, CancellationToken ct)
    {
        // The cycle may have closed or the coordinator changed during inspection.
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await unitOfWork.ReviewCycles.LockForEntryAsync(artifact.ReviewEntryId, ct);
        var saved = await unitOfWork.Artifacts.TrySaveInspectionAsync(artifact, result, ct);
        await transaction.CommitAsync(ct);
        return saved;
    }
}
