using PetPilot.App.Settings;

namespace PetPilot.App.Agent;

public interface IAgentRuntime
{
    AgentRuntimeType RuntimeType { get; }

    Task<AgentResponse> GenerateReplyAsync(
        AgentRequest request,
        AiChatSettings settings,
        Action<string>? debugLog = null,
        CancellationToken cancellationToken = default);
}

