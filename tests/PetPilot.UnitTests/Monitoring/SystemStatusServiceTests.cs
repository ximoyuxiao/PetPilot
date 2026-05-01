using PetPilot.Application.Monitoring;
using PetPilot.Application.Settings;
using PetPilot.Domain.Monitoring;

namespace PetPilot.UnitTests.Monitoring;

public class SystemStatusServiceTests
{
    [Fact]
    public async Task GetSnapshotAsync_ShouldMapMetricsToSnapshot()
    {
        var reader = new StubMetricsReader(new RawSystemMetrics(
            DateTimeOffset.Parse("2026-04-09T10:30:00+08:00"),
            CpuUsagePercent: 88,
            MemoryUsagePercent: 42));

        var thresholdsProvider = new InMemoryMonitorThresholdsProvider(new MonitorThresholds());
        var sut = new SystemStatusService(reader, thresholdsProvider);

        var snapshot = await sut.GetSnapshotAsync();

        Assert.Equal(MonitorAlertLevel.Critical, snapshot.AlertLevel);
        Assert.Equal(88, snapshot.CpuUsagePercent);
        Assert.Equal(42, snapshot.MemoryUsagePercent);
        Assert.Contains("负载偏高", snapshot.HintMessage);
    }

    [Fact]
    public async Task GetSnapshotAsync_ShouldUseUpdatedThresholds()
    {
        var reader = new StubMetricsReader(new RawSystemMetrics(
            DateTimeOffset.Now,
            CpuUsagePercent: 60,
            MemoryUsagePercent: 60));

        var thresholdsProvider = new InMemoryMonitorThresholdsProvider(new MonitorThresholds(50, 70, 50, 70));
        var sut = new SystemStatusService(reader, thresholdsProvider);

        var warning = await sut.GetSnapshotAsync();
        Assert.Equal(MonitorAlertLevel.Warning, warning.AlertLevel);

        thresholdsProvider.Update(new MonitorThresholds(80, 95, 80, 95));
        var normal = await sut.GetSnapshotAsync();
        Assert.Equal(MonitorAlertLevel.Normal, normal.AlertLevel);
    }

    private sealed class StubMetricsReader : ISystemMetricsReader
    {
        private readonly RawSystemMetrics _metrics;

        public StubMetricsReader(RawSystemMetrics metrics)
        {
            _metrics = metrics;
        }

        public ValueTask<RawSystemMetrics> ReadAsync(CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult(_metrics);
        }
    }
}
