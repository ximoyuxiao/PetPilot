namespace PetPilot.App.Application.Tracing;

public interface ITraceContextAccessor
{
    TraceContext? Current { get; }
    TraceContext CurrentOrCreate(string stage);
    IDisposable Push(TraceContext context);
}

