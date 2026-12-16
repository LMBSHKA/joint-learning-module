namespace Application.Extensions;

internal static class TimeExtensions
{
    // Keep API and audit timestamps identical to the value persisted in PostgreSQL.
    internal static DateTimeOffset ToMicrosecondPrecision(this DateTimeOffset value) =>
        value.AddTicks(-(value.Ticks % TimeSpan.TicksPerMicrosecond));
}
