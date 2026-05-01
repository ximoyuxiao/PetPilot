namespace PetPilot.Application.Processes;

public interface IProcessInspectorService
{
    ValueTask<IReadOnlyList<ProcessUsage>> GetTopByMemoryAsync(int count = 5, CancellationToken cancellationToken = default);
    ValueTask<IReadOnlyList<SuspiciousProcessFinding>> ScanSuspiciousProcessesAsync(int maxFindings = 5, CancellationToken cancellationToken = default);
    ValueTask<ProcessActionResult> TerminateProcessAsync(int processId, CancellationToken cancellationToken = default);
}
