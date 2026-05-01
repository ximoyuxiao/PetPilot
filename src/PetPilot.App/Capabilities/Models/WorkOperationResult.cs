namespace PetPilot.App.Capabilities.Models;

public sealed record WorkOperationResult(
    bool Success,
    bool IsWorking,
    int Hunger,
    int Mood,
    int Energy,
    int WorkRemainingSeconds,
    string Message);

