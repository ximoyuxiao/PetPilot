using PetPilot.Application.Processes;

namespace PetPilot.App.Capabilities;

public interface IProcessSecurityService
{
    Task<IReadOnlyList<ProcessUsage>> GetTopProcessesAsync(int count, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SuspiciousProcessFinding>> ScanSuspiciousAsync(int maxFindings, CancellationToken cancellationToken = default);
    Task<ProcessActionResult> TerminateAsync(int processId, CancellationToken cancellationToken = default);
}

