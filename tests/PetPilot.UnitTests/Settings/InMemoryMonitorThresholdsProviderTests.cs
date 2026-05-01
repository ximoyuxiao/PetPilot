using PetPilot.Application.Settings;
using PetPilot.Domain.Monitoring;

namespace PetPilot.UnitTests.Settings;

public class InMemoryMonitorThresholdsProviderTests
{
    [Fact]
    public void Update_ShouldReplaceCurrentThresholds()
    {
        var provider = new InMemoryMonitorThresholdsProvider(new MonitorThresholds());
        var next = new MonitorThresholds(55, 77, 66, 88);

        provider.Update(next);

        Assert.Equal(next, provider.Current);
    }
}
