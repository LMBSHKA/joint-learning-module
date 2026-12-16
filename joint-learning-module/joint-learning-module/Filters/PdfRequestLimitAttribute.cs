using Microsoft.AspNetCore.Mvc.Filters;
using Models.Entities;
using Models.Exceptions;

namespace Review.Api.Filters;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class PdfRequestLimitAttribute : Attribute, IAsyncResourceFilter
{
    // Reject oversized envelopes before form binding. The file itself has an independent limit.
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        if (context.HttpContext.Request.ContentLength > Artifact.MaxSize + 128 * 1024)
            throw DomainException.FileTooLarge();
        await next();
    }
}
