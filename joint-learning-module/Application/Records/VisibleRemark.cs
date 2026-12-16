using Application.Enums;
using Application.Teams;
using Models.Entities;

namespace Application.Records;

internal sealed record VisibleRemark(ReviewEntry Entry, Remark Remark, TeamRoster Roster, Role[] Roles);
