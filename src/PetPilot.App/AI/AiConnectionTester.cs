using System.IO;
using System.Text.Json;
using PetPilot.App.Settings;

namespace PetPilot.App.AI;

public sealed class AiConnectionTester
{
    private readonly IAiChatService _aiChatService;
    private readonly CommandLineAiChatService _commandLineAiChatService;

    public AiConnectionTester(IAiChatService aiChatService, CommandLineAiChatService commandLineAiChatService)
    {
        _aiChatService = aiChatService;
        _commandLineAiChatService = commandLineAiChatService;
    }

    public async ValueTask<AiConnectionTestResult> TestAsync(AiChatSettings settings, CancellationToken cancellationToken = default)
    {
        var normalized = settings.Normalize();

        if (!normalized.Enabled)
        {
            return new AiConnectionTestResult(false, "Please enable AI chat first.");
        }

        return normalized.Backend switch
        {
            AiBackendType.OpenAiCompatible => await TestOpenAiAsync(normalized, cancellationToken),
            AiBackendType.CodexCli => await TestCodexAsync(normalized, cancellationToken),
            AiBackendType.CustomCommand => await TestCommandAsync(normalized, normalized.CustomCommandTemplate, cancellationToken),
            AiBackendType.PythonService => await TestPythonServiceAsync(normalized, cancellationToken),
            _ => new AiConnectionTestResult(false, "Unknown backend."),
        };
    }

    private async ValueTask<AiConnectionTestResult> TestOpenAiAsync(AiChatSettings settings, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(settings.ApiKey))
        {
            return new AiConnectionTestResult(false, "Missing API key.");
        }

        var reply = await _aiChatService.GenerateReplyAsync(
            "hello",
            Array.Empty<string>(),
            settings,
            cancellationToken: cancellationToken);

        return string.IsNullOrWhiteSpace(reply)
            ? new AiConnectionTestResult(false, "OpenAI request did not return a valid reply.")
            : new AiConnectionTestResult(true, "OpenAI request succeeded.");
    }

    private async ValueTask<AiConnectionTestResult> TestPythonServiceAsync(AiChatSettings settings, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(settings.PythonServiceUrl))
        {
            return new AiConnectionTestResult(false, "Python service URL is empty.");
        }

        var reply = await _aiChatService.GenerateReplyAsync(
            "你好",
            Array.Empty<string>(),
            settings,
            cancellationToken: cancellationToken);

        return string.IsNullOrWhiteSpace(reply)
            ? new AiConnectionTestResult(false, "Python AI service did not return a valid reply.")
            : new AiConnectionTestResult(true, "Python AI service request succeeded.");
    }

    private async ValueTask<AiConnectionTestResult> TestCommandAsync(
        AiChatSettings settings,
        string template,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(template))
        {
            return new AiConnectionTestResult(false, "Command template is empty.");
        }

        var result = await _commandLineAiChatService.TestCommandTemplateAsync(settings, template, cancellationToken);
        if (result.Success)
        {
            return new AiConnectionTestResult(true, "Command is available.");
        }

        return new AiConnectionTestResult(false, result.Message);
    }

    private async ValueTask<AiConnectionTestResult> TestCodexAsync(AiChatSettings settings, CancellationToken cancellationToken)
    {
        var loginState = CheckCodexLoginState();
        if (!loginState.IsSuccess)
        {
            return loginState;
        }

        var templates = _commandLineAiChatService.BuildCodexCommandTemplates(settings);
        var primaryTemplate = templates.FirstOrDefault() ?? string.Empty;

        var attempts = new List<string>();
        foreach (var template in templates)
        {
            var result = await TestCommandAsync(settings, template, cancellationToken);
            if (result.IsSuccess)
            {
                if (template.Equals(primaryTemplate, StringComparison.OrdinalIgnoreCase))
                {
                    return result;
                }

                return new AiConnectionTestResult(true, $"Primary command failed, fallback succeeded: {template}");
            }

            attempts.Add(result.Message);
        }

        return new AiConnectionTestResult(false, string.Join("; ", attempts));
    }

    private static AiConnectionTestResult CheckCodexLoginState()
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        var candidatePaths = new[]
        {
            Path.Combine(userProfile, ".codex", "auth.json"),
            Path.Combine(userProfile, ".config", "codex", "auth.json"),
            Path.Combine(localAppData, "codex", "auth.json"),
        };

        var existingPath = candidatePaths.FirstOrDefault(File.Exists);
        if (string.IsNullOrWhiteSpace(existingPath))
        {
            return new AiConnectionTestResult(false, "No Codex auth.json found. Run codex login first.");
        }

        try
        {
            var raw = File.ReadAllText(existingPath);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return new AiConnectionTestResult(false, "auth.json is empty. Run codex login again.");
            }

            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.EnumerateObject().Any())
            {
                return new AiConnectionTestResult(false, "auth.json format is invalid. Run codex login again.");
            }
        }
        catch
        {
            return new AiConnectionTestResult(false, "Failed to read auth.json. Check permissions and run codex login again.");
        }

        return new AiConnectionTestResult(true, "Codex login credential detected.");
    }
}
