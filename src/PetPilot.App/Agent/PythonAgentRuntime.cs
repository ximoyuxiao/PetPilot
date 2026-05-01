using PetPilot.App.AI;
using PetPilot.App.Settings;

namespace PetPilot.App.Agent;

public sealed class PythonAgentRuntime : IAgentRuntime
{
    private readonly PythonAiChatService _pythonAiChatService;

    public PythonAgentRuntime(PythonAiChatService? pythonAiChatService = null)
    {
        _pythonAiChatService = pythonAiChatService ?? new PythonAiChatService();
    }

    public AgentRuntimeType RuntimeType => AgentRuntimeType.Python;

    public async Task<AgentResponse> GenerateReplyAsync(
        AgentRequest request,
        AiChatSettings settings,
        Action<string>? debugLog = null,
        CancellationToken cancellationToken = default)
    {
        var started = DateTime.UtcNow;
        try
        {
            var reply = await _pythonAiChatService.GenerateReplyAsync(
                request.UserInput,
                request.History,
                settings,
                debugLog,
                cancellationToken);

            if (string.IsNullOrWhiteSpace(reply))
            {
                return new AgentResponse(
                    Success: false,
                    Reply: string.Empty,
                    Runtime: RuntimeType.ToString(),
                    LatencyMs: (int)(DateTime.UtcNow - started).TotalMilliseconds,
                    Error: "Python runtime returned empty reply.");
            }

            return new AgentResponse(
                Success: true,
                Reply: reply,
                Runtime: RuntimeType.ToString(),
                LatencyMs: (int)(DateTime.UtcNow - started).TotalMilliseconds);
        }
        catch (Exception ex)
        {
            return new AgentResponse(
                Success: false,
                Reply: string.Empty,
                Runtime: RuntimeType.ToString(),
                LatencyMs: (int)(DateTime.UtcNow - started).TotalMilliseconds,
                Error: ex.Message);
        }
    }
}

