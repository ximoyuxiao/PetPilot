using PetPilot.Infrastructure.Monitoring;

namespace PetPilot.IntegrationTests.Monitoring;

public class WindowsSystemMetricsReaderTests
{
    [Fact]
    public async Task ReadAsync_ShouldReturnReasonableMetricRange()
    {
        var reader = new WindowsSystemMetricsReader();

        _ = await reader.ReadAsync();
        var metrics = await reader.ReadAsync();

        Assert.InRange(metrics.CpuUsagePercent, 0, 100);
        Assert.InRange(metrics.MemoryUsagePercent, 0, 100);
        Assert.True(metrics.CapturedAt <= DateTimeOffset.Now.AddSeconds(1));
    }
}
