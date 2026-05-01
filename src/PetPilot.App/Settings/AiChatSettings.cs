using System.IO;
using PetPilot.App.Agent;

namespace PetPilot.App.Settings;

public sealed record AiChatSettings(
    bool Enabled = false,
    bool DebugMode = false,
    string Locale = "zh-CN",
    AgentRuntimeType AgentRuntime = AgentRuntimeType.Python,
    AiBackendType Backend = AiBackendType.PythonService,
    string PythonServiceUrl = "http://127.0.0.1:8765",
    string PythonServiceToken = "",
    bool PythonAutoStartEnabled = true,
    string PythonServiceConfigPath = "",
    string BaseUrl = "http://127.0.0.1:11434/v1",
    string ApiKey = "ollama",
    string Model = "qwen3.5:4b",
    string SystemPrompt = "你是用户的专属桌面宠物助手。请使用自然、温暖、简洁的中文回复，优先直接回答问题。避免夸张叠词、避免连续称呼“主人主人”、避免过多表情符号。当请求超出当前能力（例如联网检索）时，先诚实说明限制，再给出当前可执行的替代方案。不要主动出题，不要长篇推理，不要自问自答。",
    double Temperature = 0.7,
    string CodexCommandTemplate = "codex exec --skip-git-repo-check \"$env:PETPILOT_PROMPT\"",
    bool CodexHttpOnly = true,
    bool CodexDisablePlugins = true,
    CodexPermissionLevel CodexPermission = CodexPermissionLevel.WorkspaceWrite,
    string CustomCommandTemplate = "",
    int CommandTimeoutSeconds = 45,
    bool TraceEnabled = true,
    string TracePath = "",
    int TraceRotateMb = 10,
    string TraceLevel = "info",
    bool PluginsEnabled = true,
    string PluginsSources = "local,nuget,marketplace",
    bool PluginsDevModeAllowAll = true,
    string ClientId = "",
    string ChatHistoryDbPath = "")
{
    public const string DefaultSystemPrompt =
        "你是用户的专属桌面宠物助手。"
        + "请使用自然、温暖、简洁的中文回复，优先直接回答问题。"
        + "避免夸张叠词、避免连续称呼“主人主人”、避免过多表情符号。"
        + "当请求超出当前能力（例如联网检索）时，先诚实说明限制，再给出当前可执行的替代方案。"
        + "不要主动出题，不要长篇推理，不要自问自答。";

    private const string LegacyDefaultSystemPromptV1 =
        "你是用户的专属桌面宠物助手，名字叫派派。你是“我的宠物”，要用亲密、可爱、自然的语气和我对话。回复自然完整，优先直接回答，不要主动出题，不要长篇推理，不要自问自答。";

    private const string LegacyDefaultSystemPromptV2 =
        "你是用户的专属桌面宠物助手，名字叫派派。你是“我的宠物”，要用亲密、可爱、自然的口吻和我对话。回复自然完整，优先直接回答，不要主动出题，不要长篇推理，不要自问自答。";

    private static string ReadDefault(string envName, string fallback)
    {
        var value = Environment.GetEnvironmentVariable(envName);
        return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
    }

    public static string DefaultPythonServiceUrl => ReadDefault("PETPILOT_DEFAULT_PYTHON_SERVICE_URL", "http://127.0.0.1:8765");
    public static string DefaultBaseUrl => ReadDefault("PETPILOT_DEFAULT_BASE_URL", "http://127.0.0.1:11434/v1");
    public static string DefaultApiKey => ReadDefault("PETPILOT_DEFAULT_API_KEY", "ollama");
    public static string DefaultModel => ReadDefault("PETPILOT_DEFAULT_MODEL", "qwen3.5:4b");
    public static string DefaultChatHistoryDbPath => ReadDefault(
        "PETPILOT_DEFAULT_CHAT_HISTORY_DB_PATH",
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PetPilot", "chat-history.db"));

    public AiChatSettings Normalize()
    {
        var normalizedBaseUrl = string.IsNullOrWhiteSpace(BaseUrl)
            ? DefaultBaseUrl
            : BaseUrl.Trim().TrimEnd('/');
        var normalizedPythonServiceUrl = string.IsNullOrWhiteSpace(PythonServiceUrl)
            ? DefaultPythonServiceUrl
            : PythonServiceUrl.Trim().TrimEnd('/');
        var normalizedPythonServiceConfigPath = PythonServiceConfigPath?.Trim() ?? string.Empty;
        var normalizedModel = string.IsNullOrWhiteSpace(Model)
            ? DefaultModel
            : Model.Trim();
        var normalizedPrompt = string.IsNullOrWhiteSpace(SystemPrompt)
            ? DefaultSystemPrompt
            : NormalizeSystemPrompt(SystemPrompt);
        var normalizedTemperature = Math.Clamp(Temperature, 0, 2);
        var normalizedTimeout = Math.Clamp(CommandTimeoutSeconds, 10, 180);
        var normalizedLocale = string.IsNullOrWhiteSpace(Locale) ? "zh-CN" : Locale.Trim();
        var normalizedRuntime = AgentRuntime switch
        {
            AgentRuntimeType.CSharp => AgentRuntimeType.CSharp,
            _ => AgentRuntimeType.Python,
        };
        var normalizedBackend = Backend switch
        {
            AiBackendType.OpenAiCompatible => AiBackendType.OpenAiCompatible,
            AiBackendType.CodexCli => AiBackendType.CodexCli,
            AiBackendType.CustomCommand => AiBackendType.CustomCommand,
            AiBackendType.PythonService => AiBackendType.PythonService,
            _ => AiBackendType.PythonService,
        };
        var normalizedCodexTemplate = string.IsNullOrWhiteSpace(CodexCommandTemplate)
            ? "codex exec --skip-git-repo-check \"$env:PETPILOT_PROMPT\""
            : CodexCommandTemplate.Trim();
        var normalizedCodexPermission = CodexPermission switch
        {
            CodexPermissionLevel.ReadOnly => CodexPermissionLevel.ReadOnly,
            CodexPermissionLevel.WorkspaceWrite => CodexPermissionLevel.WorkspaceWrite,
            CodexPermissionLevel.DangerFullAccess => CodexPermissionLevel.DangerFullAccess,
            _ => CodexPermissionLevel.WorkspaceWrite,
        };
        var normalizedChatHistoryDbPath = string.IsNullOrWhiteSpace(ChatHistoryDbPath)
            ? DefaultChatHistoryDbPath
            : ChatHistoryDbPath.Trim();
        if (!Path.IsPathRooted(normalizedChatHistoryDbPath))
        {
            normalizedChatHistoryDbPath = Path.GetFullPath(normalizedChatHistoryDbPath);
        }

        return this with
        {
            DebugMode = DebugMode,
            Locale = normalizedLocale,
            AgentRuntime = normalizedRuntime,
            Backend = normalizedBackend,
            PythonServiceUrl = normalizedPythonServiceUrl,
            PythonServiceToken = PythonServiceToken?.Trim() ?? string.Empty,
            PythonAutoStartEnabled = PythonAutoStartEnabled,
            PythonServiceConfigPath = normalizedPythonServiceConfigPath,
            BaseUrl = normalizedBaseUrl,
            ApiKey = string.IsNullOrWhiteSpace(ApiKey) ? DefaultApiKey : ApiKey.Trim(),
            Model = normalizedModel,
            SystemPrompt = normalizedPrompt,
            Temperature = normalizedTemperature,
            CommandTimeoutSeconds = normalizedTimeout,
            CodexCommandTemplate = normalizedCodexTemplate,
            CodexHttpOnly = CodexHttpOnly,
            CodexDisablePlugins = CodexDisablePlugins,
            CodexPermission = normalizedCodexPermission,
            CustomCommandTemplate = CustomCommandTemplate?.Trim() ?? string.Empty,
            TraceEnabled = TraceEnabled,
            TracePath = TracePath?.Trim() ?? string.Empty,
            TraceRotateMb = Math.Clamp(TraceRotateMb, 1, 256),
            TraceLevel = string.IsNullOrWhiteSpace(TraceLevel) ? "info" : TraceLevel.Trim(),
            PluginsEnabled = PluginsEnabled,
            PluginsSources = string.IsNullOrWhiteSpace(PluginsSources) ? "local,nuget,marketplace" : PluginsSources.Trim(),
            PluginsDevModeAllowAll = PluginsDevModeAllowAll,
            ClientId = ClientId?.Trim() ?? string.Empty,
            ChatHistoryDbPath = normalizedChatHistoryDbPath,
        };
    }

    private static string NormalizeSystemPrompt(string prompt)
    {
        var normalized = prompt.Trim();
        if (string.Equals(normalized, LegacyDefaultSystemPromptV1, StringComparison.Ordinal)
            || string.Equals(normalized, LegacyDefaultSystemPromptV2, StringComparison.Ordinal))
        {
            return DefaultSystemPrompt;
        }

        return normalized;
    }
}
