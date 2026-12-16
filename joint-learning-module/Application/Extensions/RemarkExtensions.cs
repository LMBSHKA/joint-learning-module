using Models.Entities;
using Models.Enums;

namespace Application.Extensions;

internal static class RemarkExtensions
{
    internal static bool IsOpen(this Remark remark) =>
        remark.State is RemarkState.New or RemarkState.Accepted or RemarkState.Disputed or RemarkState.InReview;

    internal static bool HasActiveTask(this Remark remark) =>
        remark.Task != null && remark.State is RemarkState.Accepted or RemarkState.InReview;
}
