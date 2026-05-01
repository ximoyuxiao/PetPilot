using System.Text.Json.Serialization;

namespace PetPilot.App.Application.Tracing;

public sealed record TraceEvent(
    DateTimeOffset TimestampUtc,
    string TraceId,
    string SpanId,
    string? ParentSpanId,
    string Stage,
    string Component,
    string Action,
    long? DurationMs,
    TraceStatus Status,
    string? Error,
    IReadOnlyDictionary<string, string>? Metadata);

public sealed record TraceContext(
    string TraceId,
    string SpanId,
    string? ParentSpanId)
{
    public static TraceContext CreateRoot(string? traceId = null)
    {
        return new TraceContext(
            traceId ?? Guid.NewGuid().ToString("N"),
            Guid.NewGuid().ToString("N")[..16],
            null);
    }

    public TraceContext CreateChild()
    {
        var currentSpan = SpanId;
        return this with
        {
            SpanId = Guid.NewGuid().ToString("N")[..16],
            ParentSpanId = currentSpan,
        };
    }
}
