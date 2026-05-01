using PetPilot.Infrastructure.Processes;

namespace PetPilot.IntegrationTests.Processes;

public class WindowsProcessInspectorServiceTests
{
    [Fact]
    public async Task GetTopByMemoryAsync_ShouldReturnBoundedList()
    {
        var service = new WindowsProcessInspectorService();

        var result = await service.GetTopByMemoryAsync(5);

        Assert.True(result.Count <= 5);
        Assert.All(result, x => Assert.True(x.MemoryMb >= 0));
    }

    [Fact]
    public async Task ScanSuspiciousProcessesAsync_ShouldReturnBoundedList()
    {
        var service = new WindowsProcessInspectorService();

        var result = await service.ScanSuspiciousProcessesAsync(5);

        Assert.True(result.Count <= 5);
    }
}
