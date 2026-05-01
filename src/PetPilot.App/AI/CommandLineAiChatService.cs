using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using PetPilot.App.Settings;

namespace PetPilot.App.AI;

public sealed class CommandLineAiChatService
{
    private static readonly Regex AnsiRegex = new("\\x1B\\[[0-9;]*[A-Za-z]", RegexOptions.Compiled);
    private const string LegacyCodexTemplate = "codex exec --skip-git-repo-check \"$env:PETPILOT_PROMPT\"";

    public IReadOnlyList<string> BuildCodexCommandTemplates(AiChatSettings settings)
    {
        var normalized = settings.Normalize();
        var generatedArguments = BuildGeneratedCodexArguments(normalized);
        var templates = new List<string>();

        var customTemplate = normalized.CodexCommandTemplate?.Trim();
        if (!string.IsNullOrWhiteSpace(customTemplate)
            && !customTemplate.Equals(LegacyCodexTemplate, StringComparison.OrdinalIgnoreCase))
        {
            templates.Add(customTemplate);
        }

        templates.Add($"codex {generatedArguments}");
        templates.Add($"npx --yes --no-install @openai/codex {generatedArguments}");
        templates.Add($"npx -y @openai/codex {generatedArguments}");

        return templates
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public async ValueTask<string?> GenerateReplyByCommandTemplateAsync(
        string userInput,
        IReadOnlyList<string> history,
        AiChatSettings settings,
        string commandTemplate,
        Action<string>? debugLog = null,
        CancellationToken cancellationToken = default)
    {
        var template = commandTemplate?.Trim();
        if (string.IsNullOrWhiteSpace(template))
        {
            debugLog?.Invoke("命令模板为空，跳过。");
            return null;
        }

        debugLog?.Invoke($"执行命令：{Compact(template, 78)}");
        var prompt = BuildPrompt(userInput, history, settings.SystemPrompt);
        var execution = await ExecuteCommandAsync(template, settings, prompt, userInput, debugLog, cancellationToken);
        if (!execution.Success)
        {
            debugLog?.Invoke($"命令失败：{execution.Message}");
            return null;
        }

        var merged = string.IsNullOrWhiteSpace(execution.StdOut) ? execution.StdErr : execution.StdOut;
        if (LooksLikeCommandError(merged))
        {
            var translated = TranslateKnownCommandError(CleanOutput(merged));
            debugLog?.Invoke(translated ?? $"命令输出被识别为错误文本：{Compact(CleanOutput(merged), 120)}");
            return null;
        }

        var reply = ExtractUsefulReply(merged);
        debugLog?.Invoke(string.IsNullOrWhiteSpace(reply) ? "命令完成，但未提取到有效回复。" : "命令完成，提取到有效回复。");
        return reply;
    }

    public async ValueTask<string?> GenerateReplyWithFallbackAsync(
        string userInput,
        IReadOnlyList<string> history,
        AiChatSettings settings,
        IReadOnlyList<string> commandTemplates,
        Action<string>? debugLog = null,
        CancellationToken cancellationToken = default)
    {
        var candidates = commandTemplates
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        debugLog?.Invoke($"准备尝试 {candidates.Length} 条命令链路。");
        foreach (var template in candidates)
        {
            var reply = await GenerateReplyByCommandTemplateAsync(
                userInput,
                history,
                settings,
                template,
                debugLog,
                cancellationToken);

            if (!string.IsNullOrWhiteSpace(reply))
            {
                return reply;
            }
        }

        debugLog?.Invoke("所有命令链路都没有返回有效回复。");
        return null;
    }

    public async ValueTask<(bool Success, string Message)> TestCommandTemplateAsync(
        AiChatSettings settings,
        string commandTemplate,
        CancellationToken cancellationToken = default)
    {
        var template = commandTemplate?.Trim();
        if (string.IsNullOrWhiteSpace(template))
        {
            return (false, "命令模板为空。");
        }

        var execution = await ExecuteCommandAsync(template, settings, "connection-test", "connection-test", debugLog: null, cancellationToken);
        if (!execution.Success)
        {
            if (IsNpxCommand(template) && execution.Message.Contains("超时", StringComparison.OrdinalIgnoreCase))
            {
                return (false, "npx 命令超时。首次下载可能较慢，请将超时调到 120-180 秒，或先在终端执行 npx -y @openai/codex --version 预热。");
            }

            return (false, execution.Message);
        }

        var merged = string.IsNullOrWhiteSpace(execution.StdOut) ? execution.StdErr : execution.StdOut;
        var cleaned = CleanOutput(merged);

        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return (false, "命令已执行，但没有返回内容。请检查命令模板是否正确。");
        }

        if (LooksLikeCommandError(cleaned))
        {
            return (false, TranslateKnownCommandError(cleaned) ?? "命令执行失败。请检查命令模板、终端 UTF-8 编码和登录状态。");
        }

        return (true, "OK");
    }

    private static string BuildPrompt(string userInput, IReadOnlyList<string> history, string systemPrompt)
    {
        var builder = new StringBuilder();
        builder.AppendLine(systemPrompt);
        builder.AppendLine();
        builder.AppendLine("以下是最近对话：");

        foreach (var line in history.TakeLast(10))
        {
            builder.AppendLine(line);
        }

        builder.AppendLine();
        builder.Append("用户：").AppendLine(userInput);
        builder.AppendLine("请用中文回复。只输出回复正文。");

        return builder.ToString();
    }

    private async Task<CommandExecutionResult> ExecuteCommandAsync(
        string commandTemplate,
        AiChatSettings settings,
        string prompt,
        string userInput,
        Action<string>? debugLog,
        CancellationToken cancellationToken)
    {
        var timeoutSeconds = ResolveTimeoutSeconds(commandTemplate, settings.CommandTimeoutSeconds);
        var timeoutMs = timeoutSeconds * 1000;
        var bootstrapScript = BuildBootstrapScript();
        var encodedCommand = Convert.ToBase64String(Encoding.Unicode.GetBytes(bootstrapScript));
        var sw = Stopwatch.StartNew();
        debugLog?.Invoke($"进程启动：timeout={timeoutSeconds}s。");

        var startInfo = new ProcessStartInfo
        {
            FileName = "powershell",
            Arguments = "-NoProfile -NonInteractive -EncodedCommand " + encodedCommand,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        startInfo.Environment["PETPILOT_COMMAND_TEMPLATE"] = commandTemplate;
        startInfo.Environment["PETPILOT_PROMPT"] = prompt;
        startInfo.Environment["PETPILOT_USER_INPUT"] = userInput;
        startInfo.Environment["PETPILOT_SYSTEM_PROMPT"] = settings.SystemPrompt;

        using var process = new Process
        {
            StartInfo = startInfo,
        };

        try
        {
            process.Start();

            var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
            var waitTask = process.WaitForExitAsync(cancellationToken);
            var timeoutTask = Task.Delay(timeoutMs, cancellationToken);

            var completed = await Task.WhenAny(Task.WhenAll(waitTask, outputTask, errorTask), timeoutTask);
            if (completed == timeoutTask)
            {
                TryKillProcess(process);
                sw.Stop();
                debugLog?.Invoke($"执行超时，耗时 {sw.ElapsedMilliseconds}ms。");
                return new CommandExecutionResult(false, string.Empty, string.Empty, "命令执行超时。");
            }

            var stdout = await outputTask;
            var stderr = await errorTask;
            sw.Stop();
            debugLog?.Invoke($"进程结束：exit={process.ExitCode}，耗时 {sw.ElapsedMilliseconds}ms。");

            if (process.ExitCode != 0 && string.IsNullOrWhiteSpace(stdout) && string.IsNullOrWhiteSpace(stderr))
            {
                return new CommandExecutionResult(false, stdout, stderr, $"命令退出码 {process.ExitCode}。");
            }

            return new CommandExecutionResult(true, stdout, stderr, "");
        }
        catch (Exception ex)
        {
            TryKillProcess(process);
            sw.Stop();
            debugLog?.Invoke($"执行异常：{ex.Message}");
            return new CommandExecutionResult(false, string.Empty, string.Empty, $"命令执行异常：{ex.Message}");
        }
    }

    private static string? ExtractUsefulReply(string raw)
    {
        var cleaned = CleanOutput(raw);
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return null;
        }

        var lines = cleaned
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(x => !x.StartsWith("INFO", StringComparison.OrdinalIgnoreCase))
            .Where(x => !x.StartsWith("WARNING", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        if (lines.Length == 0)
        {
            return null;
        }

        if (lines.Length == 1)
        {
            return lines[0];
        }

        return lines[^1];
    }

    private static string CleanOutput(string raw)
    {
        return AnsiRegex.Replace(raw ?? string.Empty, string.Empty)
            .Replace("\r", string.Empty)
            .Trim();
    }

    private static string BuildBootstrapScript()
    {
        return "$ErrorActionPreference='Continue'; " +
               "$utf8 = New-Object System.Text.UTF8Encoding; " +
               "[Console]::InputEncoding = $utf8; " +
               "[Console]::OutputEncoding = $utf8; " +
               "$OutputEncoding = $utf8; " +
               "try { chcp 65001 > $null } catch { }; " +
               "Invoke-Expression $env:PETPILOT_COMMAND_TEMPLATE";
    }

    private static string BuildGeneratedCodexArguments(AiChatSettings settings)
    {
        var args = new List<string>();

        if (settings.CodexDisablePlugins)
        {
            args.Add("--disable plugins");
        }

        args.AddRange(BuildPermissionArguments(settings.CodexPermission));

        if (settings.CodexHttpOnly)
        {
            args.Add("-c model_provider='openai_http'");
            args.Add("-c model_providers.openai_http.name='OpenAI HTTP'");
            args.Add("-c model_providers.openai_http.base_url='https://chatgpt.com/backend-api/codex'");
            args.Add("-c model_providers.openai_http.requires_openai_auth=true");
            args.Add("-c model_providers.openai_http.supports_websockets=false");
            args.Add("-c model_providers.openai_http.wire_api='responses'");
        }

        args.Add("exec --skip-git-repo-check \"$env:PETPILOT_PROMPT\"");
        return string.Join(" ", args);
    }

    private static IEnumerable<string> BuildPermissionArguments(CodexPermissionLevel permission)
    {
        return permission switch
        {
            CodexPermissionLevel.ReadOnly => new[] { "-s read-only", "-a never" },
            CodexPermissionLevel.WorkspaceWrite => new[] { "-s workspace-write", "-a never" },
            CodexPermissionLevel.DangerFullAccess => new[] { "-s danger-full-access", "-a never" },
            _ => new[] { "-s workspace-write", "-a never" },
        };
    }

    private static int ResolveTimeoutSeconds(string commandTemplate, int configuredTimeoutSeconds)
    {
        var timeout = Math.Clamp(configuredTimeoutSeconds, 10, 180);
        if (IsNpxCommand(commandTemplate))
        {
            return Math.Max(timeout, 120);
        }

        return timeout;
    }

    private static bool LooksLikeCommandError(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        return ContainsAny(raw,
            "FullyQualifiedErrorId",
            "CommandNotFoundException",
            "is not recognized",
            "未被识别为",
            "Exception",
            "error",
            "错误");
    }

    private static bool ContainsAny(string value, params string[] keywords)
    {
        foreach (var keyword in keywords)
        {
            if (value.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsNpxCommand(string commandTemplate)
    {
        return !string.IsNullOrWhiteSpace(commandTemplate)
            && commandTemplate.Contains("npx", StringComparison.OrdinalIgnoreCase);
    }

    private static string? TranslateKnownCommandError(string cleaned)
    {
        if (ContainsAny(
                cleaned,
                "failed to connect to websocket",
                "os error 10061",
                "目标计算机积极拒绝",
                "connection refused",
                "wss://chatgpt.com"))
        {
            return "Codex WebSocket 连接被拒绝（10061）。可在设置页启用 HTTP-only 模式绕过 WebSocket。";
        }

        if (ContainsAny(cleaned, "Access is denied", "拒绝访问", "NativeCommandFailed"))
        {
            return "检测到命令存在但无法执行（权限被拒绝）。请检查 Codex CLI 安装方式或改用 OpenAI API 模式。";
        }

        if (ContainsAny(cleaned, "CommandNotFoundException", "is not recognized", "未被识别为", "无法将", "找不到"))
        {
            return "命令不可用：未找到可执行命令，请检查是否已安装并在 PATH 中。";
        }

        if (ContainsAny(cleaned, "codex login", "not logged in", "authentication", "unauthorized", "未登录", "请先登录", "log in"))
        {
            return "Codex 尚未登录，请先在终端执行 codex login。";
        }

        if (ContainsAny(cleaned, "Not inside a trusted directory", "trusted directory"))
        {
            return "当前目录未被 Codex 信任。请在命令模板加入 --skip-git-repo-check，或在受信任项目目录运行。";
        }

        return null;
    }

    private static string Compact(string text, int max = 110)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var oneLine = text.Replace("\r", " ").Replace("\n", " ").Trim();
        return oneLine.Length <= max ? oneLine : oneLine[..max] + "...";
    }

    private static void TryKillProcess(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // Ignore kill failures.
        }
    }

    private sealed record CommandExecutionResult(bool Success, string StdOut, string StdErr, string Message);
}
