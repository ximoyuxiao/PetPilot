using PetPilot.Application.Processes;

namespace PetPilot.App.Capabilities;

public sealed class DefaultProcessSecurityService : IProcessSecurityService
{
    private readonly IProcessInspectorService _processInspectorService;

    public DefaultProcessSecurityService(IProcessInspectorService processInspectorService)
    {
        _processInspectorService = processInspectorService;
    }

    public async Task<IReadOnlyList<ProcessUsage>> GetTopProcessesAsync(int count, CancellationToken cancellationToken = default)
    {
        return await _processInspectorService.GetTopByMemoryAsync(count, cancellationToken);
    }

    public async Task<IReadOnlyList<SuspiciousProcessFinding>> ScanSuspiciousAsync(int maxFindings, CancellationToken cancellationToken = default)
    {
        return await _processInspectorService.ScanSuspiciousProcessesAsync(maxFindings, cancellationToken);
    }

    public async Task<ProcessActionResult> TerminateAsync(int processId, CancellationToken cancellationToken = default)
    {
        return await _processInspectorService.TerminateProcessAsync(processId, cancellationToken);
    }
}

