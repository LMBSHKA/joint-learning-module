using Application.Enums;
using Application.Teams;
using Models.Entities;

namespace Application.Records;

internal sealed record VisibleEntry(ReviewEntry Entry, TeamRoster Roster, Role[] Roles);
