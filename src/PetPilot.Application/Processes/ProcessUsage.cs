namespace PetPilot.Application.Processes;

public sealed record ProcessUsage(
    int ProcessId,
    string ProcessName,
    double MemoryMb,
    bool IsResponding);
