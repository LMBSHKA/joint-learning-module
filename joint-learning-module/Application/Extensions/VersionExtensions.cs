using Models.Exceptions;
using Models.Interfaces;

namespace Application.Extensions;

public static class VersionExtensions
{
    public static void Advance(this IVersioned entity, int expectedVersion)
    {
        if (entity.Version != expectedVersion)
            throw DomainException.Conflict(entity.Version);
        entity.Version++;
    }
}
