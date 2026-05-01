using PetPilot.App.Agent;
using PetPilot.App.Settings;

namespace PetPilot.App.Capabilities;

public sealed class DefaultChatService : IChatService
{
    private readonly Func<AiChatSettings, IAgentRuntime> _runtimeResolver;

    public DefaultChatService(Func<AiChatSettings, IAgentRuntime> runtimeResolver)
    {
        _runtimeResolver = runtimeResolver;
    }

    public async Task<string?> GenerateReplyAsync(
        string userInput,
        IReadOnlyList<string> history,
        AiChatSettings settings,
        Action<string>? debugLog = null,
        CancellationToken cancellationToken = default)
    {
        var runtime = _runtimeResolver(settings);
        var response = await runtime.GenerateReplyAsync(
            new AgentRequest(userInput, history),
            settings,
            debugLog,
            cancellationToken);

        if (!response.Success)
        {
            debugLog?.Invoke($"Agent runtime `{runtime.RuntimeType}` 失败：{response.Error}");
            return null;
        }

        return response.Reply;
    }
}
