namespace PetPilot.Application.Monitoring;

public interface ISystemMetricsReader
{
    ValueTask<RawSystemMetrics> ReadAsync(CancellationToken cancellationToken = default);
}
