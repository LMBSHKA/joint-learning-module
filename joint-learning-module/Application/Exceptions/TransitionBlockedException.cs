using Application.DTO.Cycles;
using Models.Exceptions;

namespace Application.Exceptions;

public sealed class TransitionBlockedException(Issue[] blockers, string message = "Исправьте настройки запуска.")
    : DomainException("TRANSITION_BLOCKED", message)
{
    public Issue[] Blockers { get; } = blockers;
}
