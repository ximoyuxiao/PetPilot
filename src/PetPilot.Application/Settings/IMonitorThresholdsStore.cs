using PetPilot.Domain.Monitoring;

namespace PetPilot.Application.Settings;

public interface IMonitorThresholdsStore
{
    ValueTask<MonitorThresholds> LoadAsync(CancellationToken cancellationToken = default);
    ValueTask SaveAsync(MonitorThresholds thresholds, CancellationToken cancellationToken = default);
}
