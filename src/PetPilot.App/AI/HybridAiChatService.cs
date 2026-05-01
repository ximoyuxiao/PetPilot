using PetPilot.App.Settings;

namespace PetPilot.App.AI;

public sealed class HybridAiChatService : IAiChatService
{
    private readonly OpenAiCompatibleChatService _openAiService;
    private readonly CommandLineAiChatService _commandService;
    private readonly PythonAiChatService _pythonService;

    public HybridAiChatService(
        OpenAiCompatibleChatService? openAiService = null,
        CommandLineAiChatService? commandService = null,
        PythonAiChatService? pythonService = null)
    {
        _openAiService = openAiService ?? new OpenAiCompatibleChatService();
        _commandService = commandService ?? new CommandLineAiChatService();
        _pythonService = pythonService ?? new PythonAiChatService();
    }

    public async ValueTask<string?> GenerateReplyAsync(
        string userInput,
        IReadOnlyList<string> history,
        AiChatSettings settings,
        Action<string>? debugLog = null,
        CancellationToken cancellationToken = default)
    {
        var normalized = settings.Normalize();
        if (!normalized.Enabled)
        {
            debugLog?.Invoke("AI: 已关闭。");
            return null;
        }

        return normalized.Backend switch
        {
            AiBackendType.OpenAiCompatible => await _openAiService.GenerateReplyAsync(
                userInput,
                history,
                normalized,
                debugLog,
                cancellationToken),
            AiBackendType.CodexCli => await _commandService.GenerateReplyWithFallbackAsync(
                userInput,
                history,
                normalized,
                _commandService.BuildCodexCommandTemplates(normalized),
                debugLog,
                cancellationToken),
            AiBackendType.CustomCommand => await _commandService.GenerateReplyByCommandTemplateAsync(
                userInput,
                history,
                normalized,
                normalized.CustomCommandTemplate,
                debugLog,
                cancellationToken),
            AiBackendType.PythonService => await _pythonService.GenerateReplyAsync(
                userInput,
                history,
                normalized,
                debugLog,
                cancellationToken),
            _ => null,
        };
    }
}
