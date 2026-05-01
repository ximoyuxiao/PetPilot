using PetPilot.Domain.Monitoring;

namespace PetPilot.Application.Settings;

public interface IMonitorThresholdsProvider
{
    MonitorThresholds Current { get; }
    void Update(MonitorThresholds thresholds);
}
