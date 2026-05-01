using System.Globalization;

namespace PetPilot.App.Localization;

public sealed class DictionaryLocalizer : ILocalizer
{
    private static readonly Dictionary<string, Dictionary<string, string>> Resources = new(StringComparer.OrdinalIgnoreCase)
    {
        ["zh-CN"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["chat.thinking"] = "让我想一下...",
            ["chat.agent_unavailable"] = "这次 AI 回复失败了，可能是命令超时。你可以再试一次，或去设置页点击“测试连接”。",
            ["hint.use_context_menu"] = "系统相关操作我放到右键菜单了，直接右键点我就能用：查看系统状态 / 高占用进程 / 可疑进程扫描。",
            ["system.no_process_data"] = "当前没有读取到可用进程。",
        },
        ["en-US"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["chat.thinking"] = "Let me think...",
            ["chat.agent_unavailable"] = "AI reply failed, likely timeout. Please retry or test connection in settings.",
            ["hint.use_context_menu"] = "System actions are available from the pet context menu: status / top processes / suspicious scan.",
            ["system.no_process_data"] = "No process data is available right now.",
        },
    };

    public DictionaryLocalizer(string? culture)
    {
        Culture = NormalizeCulture(culture);
    }

    public string Culture { get; }

    public string Get(string key, params object[] args)
    {
        var value = TryGet(Culture, key)
            ?? TryGet("zh-CN", key)
            ?? key;

        if (args is { Length: > 0 })
        {
            return string.Format(CultureInfo.InvariantCulture, value, args);
        }

        return value;
    }

    private static string? TryGet(string culture, string key)
    {
        if (!Resources.TryGetValue(culture, out var dictionary))
        {
            return null;
        }

        return dictionary.TryGetValue(key, out var value) ? value : null;
    }

    private static string NormalizeCulture(string? culture)
    {
        if (string.IsNullOrWhiteSpace(culture))
        {
            return "zh-CN";
        }

        return culture.Trim().ToLowerInvariant() switch
        {
            "en" => "en-US",
            "en-us" => "en-US",
            "zh" => "zh-CN",
            "zh-cn" => "zh-CN",
            _ => "zh-CN",
        };
    }
}
