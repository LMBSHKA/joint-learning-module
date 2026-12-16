using Application.DTO.Courses;
using Models.Enums;

namespace Application.DTO.Cycles;

public sealed record DeadlineExtension(int Version, CycleState Stage, DateTimeOffset PreviousDueAt,
    DateTimeOffset DueAt, UserInfo Teacher, string Reason, DateTimeOffset CreatedAt);
