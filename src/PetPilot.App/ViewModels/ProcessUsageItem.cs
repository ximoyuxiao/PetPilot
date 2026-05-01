namespace PetPilot.App.ViewModels;

public sealed record ProcessUsageItem(
    int ProcessId,
    string ProcessName,
    string MemoryText,
    string RespondingText);
