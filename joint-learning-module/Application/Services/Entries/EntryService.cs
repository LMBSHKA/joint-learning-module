using Application.DTO.Courses;
using Application.DTO.Entries;
using Application.Enums;
using Application.Exceptions;
using Application.Extensions;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Interfaces.Storage;
using Application.Mapping;
using Application.Records;
using Application.Rules;
using Models.Entities;
using Models.Enums;
using Models.Exceptions;

namespace Application.Services.Entries;

public sealed class EntryService(
    IUnitOfWork unitOfWork,
    ICourseAccessService access,
    ITeamDirectory directory,
    ICycleViews views,
    IPdfStore store,
    IAuditTrail audit,
    TimeProvider clock) : IEntryService
{
    public async Task<Entry> SubmitAsync(Guid entryId, SubmitVersionInput input, Guid key, CancellationToken ct)
    {
        var actor = access.Current;
        var entry = await unitOfWork.ReviewEntries.FindForUpdateAsync(entryId, ct)
            ?? throw DomainException.NotFound();
        var cycle = await unitOfWork.ReviewCycles.GetByIdAsync(entry.CycleId, ct)
            ?? throw DomainException.NotFound();
        var member = await access.RequireAsync(cycle.CourseId, ct);
        if (actor.Id != entry.CoordinatorId ||
            !await unitOfWork.TeamMemberships.IsActiveAsync(actor.Id, entry.TeamId, cycle.CourseId, ct))
            throw DomainException.Forbidden();

        if (await IsReplayAsync(actor.Id, key, entryId, input, ct))
            return await GetAsync(entryId, ct);

        entry.Advance(input.ExpectedVersion);
        if (cycle.State != CycleState.Submission || member.Course.ClosedAt != null ||
            await unitOfWork.WorkVersions.AnyForEntryAsync(entryId, ct))
        {
            // A concurrent request may have committed between our first two reads.
            if (await IsReplayAsync(actor.Id, key, entryId, input, ct))
                return await GetAsync(entryId, ct);
            throw DomainException.Blocked();
        }

        var artifact = await unitOfWork.Artifacts.GetByIdAsync(input.ArtifactId, ct);
        if (artifact == null || artifact.ReviewEntryId != entryId || artifact.CourseId != cycle.CourseId
            || artifact.OwnerId != actor.Id || artifact.DeletedAt != null)
            throw DomainException.NotFound();
        await using var verified = await OpenReadyAsync(artifact, ct);
        var now = clock.GetUtcNow();
        if (now >= cycle.SubmissionDueAt)
            throw new DomainException("DEADLINE_EXPIRED", "Срок сдачи истёк.");

        var version = new WorkVersion
        {
            ReviewEntryId = entryId,
            Number = 1,
            ArtifactId = artifact.Id,
            AuthorId = actor.Id,
            SubmittedAt = now,
            IdempotencyKey = key,
            ExpectedVersion = input.ExpectedVersion
        };
        unitOfWork.WorkVersions.Add(version);
        audit.Record(cycle.CourseId, actor.Id, "entry", entryId, "submitVersion",
            new { versionId = version.Id, version.Number, version.ArtifactId, version.SubmittedAt });
        try
        {
            // EF commits the entry revision, immutable version and audit event together.
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (Exception error) when (error is PersistenceException or DomainException { Code: "VERSION_CONFLICT" })
        {
            if (!await IsReplayAsync(actor.Id, key, entryId, input, ct))
            {
                var current = await unitOfWork.ReviewEntries.GetByIdAsync(entryId, ct);
                if (current != null && current.Version != input.ExpectedVersion)
                    throw DomainException.Conflict(current.Version);
                throw;
            }
        }
        return await GetAsync(entryId, ct);
    }

    private async Task<bool> IsReplayAsync(Guid actorId, Guid key, Guid entryId, SubmitVersionInput input,
        CancellationToken ct)
    {
        var previous = await unitOfWork.WorkVersions.FindSubmissionAsync(actorId, key, ct);
        if (previous == null)
            return false;
        if (previous.ReviewEntryId != entryId || previous.ArtifactId != input.ArtifactId
            || previous.ExpectedVersion != input.ExpectedVersion)
            throw DomainException.IdempotencyConflict();
        return true;
    }

    private async Task<Stream> OpenReadyAsync(Artifact artifact, CancellationToken ct)
    {
        if (artifact.State == ArtifactState.Quarantined)
            throw DomainException.FileQuarantined();
        if (artifact.State != ArtifactState.Ready || artifact.DeletedAt != null)
            throw DomainException.FileNotReady();
        try
        {
            return await store.OpenVerifiedAsync(artifact, ct);
        }
        catch (InvalidDataException)
        {
            throw DomainException.FileQuarantined();
        }
        catch (IOException)
        {
            throw DomainException.FileNotReady();
        }
    }

    private async Task<VisibleEntry> RequireVisibleAsync(Guid entryId, CancellationToken ct)
    {
        var entry = await unitOfWork.ReviewEntries.FindWithDetailsAsync(entryId, ct)
            ?? throw DomainException.NotFound();
        var cycle = entry.Cycle;
        var member = await access.RequireAsync(cycle.CourseId, ct);
        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        var roles = CycleRules.Roles(cycle, entry, member, roster);
        if (!CycleRules.CanViewEntry(roles, cycle.State, entry.ReviewVersionId))
            throw DomainException.NotFound();

        return new VisibleEntry(entry, roster, roles);
    }

    public async Task<Entry> GetAsync(Guid entryId, CancellationToken ct)
    {
        var (entry, roster, roles) = await RequireVisibleAsync(entryId, ct);
        var cycle = entry.Cycle;
        var versions = entry.Versions.OrderByDescending(v => v.Number)
            .Select(v => new WorkVersionInfo(v.Id, v.Number, v.Artifact.Filename, v.Artifact.SizeBytes,
                v.Artifact.MediaType, v.SubmittedAt, new UserInfo(v.AuthorId, v.Author.DisplayName),
                v.Id == entry.ReviewVersionId)).ToArray();
        var hasReadyUpload = cycle.State == CycleState.Submission && roles.Contains(Role.Coordinator)
            && (await unitOfWork.Artifacts.ReadyEntryIdsAsync(cycle.Id, access.Current.Id, ct)).Contains(entry.Id);
        return new Entry(views.Summary(entry, roster, roles, cycle, hasReadyUpload), cycle.ToRef(),
            cycle.Assignment.ToRef(), cycle.ToDeadlines(), versions, []);
    }

    public async Task<VersionFile> OpenFileAsync(Guid versionId, CancellationToken ct)
    {
        var version = await unitOfWork.WorkVersions.GetByIdAsync(versionId, ct)
            ?? throw DomainException.NotFound();
        var visible = await RequireVisibleAsync(version.ReviewEntryId, ct);
        var file = visible.Entry.Versions.SingleOrDefault(v => v.Id == versionId)?.Artifact;
        if (file == null || file.ReviewEntryId != visible.Entry.Id || file.CourseId != visible.Entry.Cycle.CourseId
            || file.DeletedAt != null)
            throw DomainException.NotFound();

        return new VersionFile(file.Filename, await OpenReadyAsync(file, ct));
    }
}
