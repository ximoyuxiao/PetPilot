using PetPilot.Application.Monitoring;
using PetPilot.Domain.Monitoring;

namespace PetPilot.App.Capabilities;

public sealed class DefaultSystemMonitorService : ISystemMonitorService
{
    private readonly ISystemStatusService _statusService;

    public DefaultSystemMonitorService(ISystemStatusService statusService)
    {
        _statusService = statusService;
    }

    public async Task<SystemSnapshot> ReadSnapshotAsync(CancellationToken cancellationToken = default)
    {
        return await _statusService.GetSnapshotAsync(cancellationToken);
    }
}

