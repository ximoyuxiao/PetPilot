namespace PetPilot.App.Agent;

public sealed record AgentRequest(
    string UserInput,
    IReadOnlyList<string> History);

public sealed record AgentResponse(
    bool Success,
    string Reply,
    string Runtime,
    int? LatencyMs = null,
    string? Error = null);

