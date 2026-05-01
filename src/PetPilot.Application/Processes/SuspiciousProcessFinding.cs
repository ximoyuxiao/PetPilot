namespace PetPilot.Application.Processes;

public sealed record SuspiciousProcessFinding(
    int ProcessId,
    string ProcessName,
    string? ExecutablePath,
    SuspiciousProcessSeverity Severity,
    int Score,
    string Reason,
    string Suggestion);
