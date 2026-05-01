namespace PetPilot.App.Capabilities.Models;

public sealed record FeedOperationResult(
    bool Success,
    int Hunger,
    int Mood,
    int Coins,
    string Message);

