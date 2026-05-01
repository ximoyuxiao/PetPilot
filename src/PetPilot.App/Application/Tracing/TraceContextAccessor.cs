using System.Threading;

namespace PetPilot.App.Application.Tracing;

public sealed class TraceContextAccessor : ITraceContextAccessor
{
    private readonly AsyncLocal<TraceContext?> _current = new();

    public TraceContext? Current => _current.Value;

    public TraceContext CurrentOrCreate(string stage)
    {
        if (_current.Value is not null)
        {
            return _current.Value;
        }

        var created = TraceContext.CreateRoot();
        _current.Value = created;
        return created;
    }

    public IDisposable Push(TraceContext context)
    {
        var previous = _current.Value;
        _current.Value = context;
        return new PopScope(this, previous);
    }

    private sealed class PopScope : IDisposable
    {
        private readonly TraceContextAccessor _owner;
        private readonly TraceContext? _previous;
        private bool _disposed;

        public PopScope(TraceContextAccessor owner, TraceContext? previous)
        {
            _owner = owner;
            _previous = previous;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _owner._current.Value = _previous;
        }
    }
}

