using System.Collections.Concurrent;
using PetPilot.App.Application.Tracing;

namespace PetPilot.App.Application.Commands;

public sealed class InMemoryCommandBus : ICommandBus
{
    private readonly ConcurrentDictionary<Type, Func<object, CancellationToken, Task<object?>>> _handlers = new();
    private readonly ITraceSink _traceSink;
    private readonly ITraceContextAccessor _traceContextAccessor;

    public InMemoryCommandBus(ITraceSink traceSink, ITraceContextAccessor traceContextAccessor)
    {
        _traceSink = traceSink;
        _traceContextAccessor = traceContextAccessor;
    }

    public void Register<TCommand, TResult>(Func<TCommand, CancellationToken, Task<TResult>> handler)
        where TCommand : IAppCommand<TResult>
    {
        _handlers[typeof(TCommand)] = async (command, token) =>
        {
            var typed = command is TCommand value
                ? value
                : throw new InvalidOperationException($"Invalid command type: {command.GetType().FullName}");
            return await handler(typed, token);
        };
    }

    public async Task<TResult> SendAsync<TResult>(IAppCommand<TResult> command, CancellationToken cancellationToken = default)
    {
        if (!_handlers.TryGetValue(command.GetType(), out var handler))
        {
            throw new InvalidOperationException($"No handler registered for command `{command.GetType().Name}`.");
        }

        var context = _traceContextAccessor.CurrentOrCreate("command-bus");
        var started = DateTimeOffset.UtcNow;

        await _traceSink.WriteAsync(new TraceEvent(
            TimestampUtc: started,
            TraceId: context.TraceId,
            SpanId: context.SpanId,
            ParentSpanId: context.ParentSpanId,
            Stage: "dispatch.start",
            Component: "CommandBus",
            Action: command.Name,
            DurationMs: null,
            Status: TraceStatus.Ok,
            Error: null,
            Metadata: null), cancellationToken);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var result = await handler(command, cancellationToken);
            sw.Stop();

            await _traceSink.WriteAsync(new TraceEvent(
                TimestampUtc: DateTimeOffset.UtcNow,
                TraceId: context.TraceId,
                SpanId: context.SpanId,
                ParentSpanId: context.ParentSpanId,
                Stage: "dispatch.end",
                Component: "CommandBus",
                Action: command.Name,
                DurationMs: sw.ElapsedMilliseconds,
                Status: TraceStatus.Ok,
                Error: null,
                Metadata: null), cancellationToken);

            return result is TResult typed
                ? typed
                : throw new InvalidOperationException("Command handler returned unexpected result type.");
        }
        catch (Exception ex)
        {
            sw.Stop();
            await _traceSink.WriteAsync(new TraceEvent(
                TimestampUtc: DateTimeOffset.UtcNow,
                TraceId: context.TraceId,
                SpanId: context.SpanId,
                ParentSpanId: context.ParentSpanId,
                Stage: "dispatch.end",
                Component: "CommandBus",
                Action: command.Name,
                DurationMs: sw.ElapsedMilliseconds,
                Status: TraceStatus.Error,
                Error: ex.Message,
                Metadata: null), cancellationToken);
            throw;
        }
    }
}

