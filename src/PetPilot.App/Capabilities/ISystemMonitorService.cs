using PetPilot.Domain.Monitoring;

namespace PetPilot.App.Capabilities;

public interface ISystemMonitorService
{
    Task<SystemSnapshot> ReadSnapshotAsync(CancellationToken cancellationToken = default);
}

