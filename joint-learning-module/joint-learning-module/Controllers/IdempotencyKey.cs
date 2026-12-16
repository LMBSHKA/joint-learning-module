using Models.Exceptions;

namespace Review.Api.Controllers;

internal static class IdempotencyKey
{
    internal static void RequireSingle(HttpRequest request, Guid key)
    {
        if (key == Guid.Empty || request.Headers["Idempotency-Key"].Count != 1)
            throw DomainException.Invalid(new() { ["Idempotency-Key"] = ["Передайте один UUID операции."] });
    }
}
