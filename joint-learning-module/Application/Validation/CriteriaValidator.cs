using Application.DTO.Cycles;
using Models.Exceptions;

namespace Application.Validation;

internal static class CriteriaValidator
{
    internal static void Validate(CriterionInput[] criteria)
    {
        var errors = new Dictionary<string, string[]>();
        var positions = new HashSet<int>();
        for (var i = 0; i < criteria.Length; i++)
        {
            var item = criteria[i];
            if (item == null)
            {
                errors[$"criteria[{i}]"] = ["Укажите критерий."];
                continue;
            }
            if (item.Position is < 1 or > 5 || !positions.Add(item.Position))
                errors[$"criteria[{i}].position"] = ["Укажите уникальную позицию от 1 до 5."];
            if (!InputText.IsValid(item.Title, 200))
                errors[$"criteria[{i}].title"] = ["Укажите название от 1 до 200 символов."];
            if (item.Description != null && !InputText.IsValid(item.Description, 2000))
                errors[$"criteria[{i}].description"] = ["Укажите описание от 1 до 2000 символов или уберите его."];
        }
        if (errors.Count != 0)
            throw DomainException.Invalid(errors);
    }
}
