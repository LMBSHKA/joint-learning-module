using Models.Entities;
using Models.Enums;

namespace Application.Extensions;

internal static class RemarkExtensions
{
    internal static bool IsOpen(this Remark remark) =>
        remark.State is RemarkState.New or RemarkState.Accepted or RemarkState.Disputed or RemarkState.InReview;
}
