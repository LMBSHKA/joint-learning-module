using System.Text.Json;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Models.Entities;

namespace Application.Services.Audit;

public sealed class AuditTrail(IUnitOfWork unitOfWork, TimeProvider clock) : IAuditTrail
{
    public void Record(Guid courseId, Guid actorId, string entityType, Guid entityId, string action,
        object changes, string? reason = null, string? fromState = null, string? toState = null)
    {
        unitOfWork.AuditLog.Add(new AuditEntry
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
}
