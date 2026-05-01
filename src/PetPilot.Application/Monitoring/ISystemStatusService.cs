using PetPilot.Domain.Monitoring;

namespace PetPilot.Application.Monitoring;

public interface ISystemStatusService
{
    ValueTask<SystemSnapshot> GetSnapshotAsync(CancellationToken cancellationToken = default);
}
