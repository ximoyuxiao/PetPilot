namespace PetPilot.App.Application.Scheduling;

public sealed record TaskPolicy(
    bool AllowOverlap = false,
    int MaxRetries = 0,
    TimeSpan? Timeout = null);

