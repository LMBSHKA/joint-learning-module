using Application.DTO.Cycles;
using Application.Teams;
using Models.Exceptions;

namespace Application.Validation;

internal static class EntryValidator
{
    internal static void Validate(EntryInput[] input, TeamRoster roster)
    {
        var errors = new Dictionary<string, string[]>();
        var teams = new HashSet<Guid>();
        for (var i = 0; i < input.Length; i++)
        {
            var item = input[i];
            var field = $"entries[{i}]";
            if (item == null)
            {
                errors[field] = ["Укажите назначение."];
                continue;
            }

            if (!roster.ContainsTeam(item.TeamId) || !teams.Add(item.TeamId))
                errors[$"{field}.teamId"] = ["Выберите команду курса один раз."];
            if (!roster.IsAuthor(item.TeamId, item.CoordinatorId))
                errors[$"{field}.coordinatorId"] = ["Координатор должен входить в команду авторов."];
            if (!roster.CanReview(item.TeamId, item.ReviewerId))
                errors[$"{field}.reviewerId"] = ["Выберите рецензента из другой команды этого курса."];
            if (!InputText.IsValid(item.Reason, 2000))
                errors[$"{field}.reason"] = ["Укажите основание от 1 до 2000 символов."];
        }
        if (errors.Count != 0)
            throw DomainException.Invalid(errors);
    }
}
