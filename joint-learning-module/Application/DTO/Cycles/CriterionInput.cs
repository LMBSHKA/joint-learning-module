using System.ComponentModel.DataAnnotations;

namespace Application.DTO.Cycles;

public sealed record CriterionInput([Range(1, 5)] int Position, string Title, string? Description = null);
