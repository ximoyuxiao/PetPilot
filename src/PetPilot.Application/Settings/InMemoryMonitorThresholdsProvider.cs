using PetPilot.Domain.Monitoring;

namespace PetPilot.Application.Settings;

public sealed class InMemoryMonitorThresholdsProvider : IMonitorThresholdsProvider
{
    public InMemoryMonitorThresholdsProvider(MonitorThresholds initial)
    {
        Current = initial;
    }

    public MonitorThresholds Current { get; private set; }

    public void Update(MonitorThresholds thresholds)
    {
        Current = thresholds;
    }
}
