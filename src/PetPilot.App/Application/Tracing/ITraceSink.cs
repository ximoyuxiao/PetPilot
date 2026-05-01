namespace PetPilot.App.Application.Tracing;

public interface ITraceSink
{
    Task WriteAsync(TraceEvent traceEvent, CancellationToken cancellationToken = default);
}

