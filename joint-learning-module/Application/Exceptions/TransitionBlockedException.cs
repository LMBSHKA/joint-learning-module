using Application.DTO.Cycles;
using Models.Exceptions;

namespace Application.Exceptions;

public sealed class TransitionBlockedException(Issue[] blockers)
    : DomainException("TRANSITION_BLOCKED", "Исправьте настройки запуска.")
{
    public Issue[] Blockers { get; } = blockers;
}
