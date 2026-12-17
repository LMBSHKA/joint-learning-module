using Application.Enums;

namespace Application.DTO.Cycles;

public sealed record Readiness(CycleRef Cycle, Transition Action, bool CanProceed, Issue[] Blockers,
    Counts Counts, CycleException[] Exceptions, OpenRemark[] OpenRemarks, AllowedAction[] AllowedActions);
