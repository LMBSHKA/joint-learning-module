namespace Application.Interfaces.Services;

public interface IAuditTrail
{
    void Record(Guid courseId, Guid actorId, string entityType, Guid entityId, string action,
        object changes, string? reason = null, string? fromState = null, string? toState = null);
}
