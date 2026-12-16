using Application.DTO.Courses;
using Application.DTO.Teams;

namespace Application.Records;

public sealed record TeamMember(UserInfo User, TeamInfo Team);
