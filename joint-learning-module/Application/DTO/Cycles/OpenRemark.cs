using Application.DTO.Teams;
using Models.Enums;

namespace Application.DTO.Cycles;

public sealed record OpenRemark(Guid RemarkId, int Version, Guid EntryId, TeamInfo Team, int Number,
    RemarkState State, string Problem);
