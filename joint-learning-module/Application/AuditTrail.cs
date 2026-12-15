using System.Text.Json;
using Data;
using Microsoft.EntityFrameworkCore;
using Models;

namespace Application;

public sealed class AuditTrail(ReviewDb db, TimeProvider clock)
{
    public void Record(Guid courseId, Guid actorId, string entityType, Guid entityId, string action,
        object changes, string? reason = null, string? fromState = null, string? toState = null)
    {
        db.AuditLog.Add(new AuditEntry
        {
            CourseId = courseId,
            ActorId = actorId,
            EntityType = entityType,
            EntityId = entityId,
            Action = action,
            Changes = JsonSerializer.Serialize(changes, JsonSerializerOptions.Web),
            Reason = reason,
            FromState = fromState,
            ToState = toState,
            CreatedAt = clock.GetUtcNow()
        });
    }

    public static void Advance(IVersioned entity, int expectedVersion)
    {
        if (entity.Version != expectedVersion)
            throw DomainException.Conflict(entity.Version);
        entity.Version++;
    }

    public async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException conflict)
        {
            var entry = conflict.Entries.First();
            var values = await entry.GetDatabaseValuesAsync(ct) ?? throw DomainException.NotFound();
            throw DomainException.Conflict(values.GetValue<int>(nameof(IVersioned.Version)));
        }
    }
}
