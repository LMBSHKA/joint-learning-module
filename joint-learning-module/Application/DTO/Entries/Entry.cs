using System.Text.Json.Serialization;
using Application.DTO.Courses;
using Application.DTO.Cycles;

namespace Application.DTO.Entries;

public sealed record Entry([property: JsonPropertyName("entry")] EntrySummary Summary, CycleRef Cycle, AssignmentRef Assignment,
    Deadlines Deadlines, WorkVersionInfo[] Versions, RemarkSummary[] Remarks, ReplacementInfo[] Replacements);
