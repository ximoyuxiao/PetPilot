namespace PetPilot.App.Application.Tracing;

public sealed class NullTraceSink : ITraceSink
{
    public static NullTraceSink Instance { get; } = new();

    public Task WriteAsync(TraceEvent traceEvent, CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }
}

