using Application.DTO.Cycles;
using Application.Extensions;
using Models.Entities;
using Models.Exceptions;

namespace Application.Validation;

internal static class RemarkExceptionValidator
{
    internal static Dictionary<Guid, string> Validate(ReviewEntry[] entries, RemarkExceptionInput[] input)
    {
        var open = entries.SelectMany(e => e.Remarks).Where(r => r.IsOpen()).ToDictionary(r => r.Id);
        var errors = new Dictionary<string, string[]>();
        var reasons = new Dictionary<Guid, string>();
        for (var i = 0; i < input.Length; i++)
        {
            var item = input[i];
            var field = $"exceptions[{i}]";
            if (item == null || !open.TryGetValue(item.RemarkId, out var remark))
            {
                errors[$"{field}.remarkId"] = ["Выберите открытое замечание этого цикла."];
                continue;
            }
            if (item.ExpectedVersion != remark.Version)
                throw DomainException.Conflict(remark.Version);
            if (!InputText.IsValid(item.Reason, 2000))
                errors[$"{field}.reason"] = ["Укажите основание исключения в пределах 2000 символов."];
            else if (!reasons.TryAdd(item.RemarkId, item.Reason.Trim()))
                errors[$"{field}.remarkId"] = ["Замечание уже указано."];
        }
        if (reasons.Count != open.Count)
            errors["exceptions"] = ["Укажите отдельное основание для каждого открытого замечания."];
        if (errors.Count != 0)
            throw DomainException.Invalid(errors);
        return reasons;
    }
}
