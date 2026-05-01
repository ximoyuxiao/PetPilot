using PetPilot.Application.Settings;
using PetPilot.Domain.Monitoring;

namespace PetPilot.Application.Monitoring;

public sealed class SystemStatusService : ISystemStatusService
{
    private readonly ISystemMetricsReader _metricsReader;
    private readonly IMonitorThresholdsProvider _thresholdsProvider;

    public SystemStatusService(ISystemMetricsReader metricsReader, IMonitorThresholdsProvider thresholdsProvider)
    {
        _metricsReader = metricsReader;
        _thresholdsProvider = thresholdsProvider;
    }

    public async ValueTask<SystemSnapshot> GetSnapshotAsync(CancellationToken cancellationToken = default)
    {
        var metrics = await _metricsReader.ReadAsync(cancellationToken);
        var thresholds = _thresholdsProvider.Current;
        var level = thresholds.Evaluate(metrics.CpuUsagePercent, metrics.MemoryUsagePercent);
        var hint = thresholds.BuildHint(metrics.CpuUsagePercent, metrics.MemoryUsagePercent);

        return new SystemSnapshot(
            metrics.CapturedAt,
            metrics.CpuUsagePercent,
            metrics.MemoryUsagePercent,
            level,
            hint);
    }
}
