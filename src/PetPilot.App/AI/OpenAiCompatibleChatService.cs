using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Diagnostics;
using System.Text.RegularExpressions;
using PetPilot.App.Settings;

namespace PetPilot.App.AI;

public sealed class OpenAiCompatibleChatService : IAiChatService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly Regex ThinkBlockRegex = new(
        "<think>[\\s\\S]*?</think>",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private const string OutputGuardPrompt =
        "只输出最终回复，不要输出思考过程、不要主动出题、不要长篇推理。回复保持中文、自然、完整。";
    private readonly HttpClient _httpClient;

    public OpenAiCompatibleChatService(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(25),
        };
    }

    public async ValueTask<string?> GenerateReplyAsync(
        string userInput,
        IReadOnlyList<string> history,
        AiChatSettings settings,
        Action<string>? debugLog = null,
        CancellationToken cancellationToken = default)
    {
        var normalized = settings.Normalize();
        if (!normalized.Enabled || string.IsNullOrWhiteSpace(normalized.ApiKey))
        {
            debugLog?.Invoke("OpenAI: 已禁用或缺少 API Key。");
            return null;
        }

        debugLog?.Invoke($"OpenAI: 准备请求模型 `{normalized.Model}`。");
        var messages = BuildMessages(userInput, history, normalized.SystemPrompt);
        if (messages.Count == 0)
        {
            debugLog?.Invoke("OpenAI: 构建 messages 失败。");
            return null;
        }

        var payload = new
        {
            model = normalized.Model,
            temperature = normalized.Temperature,
            messages,
            max_tokens = 140,
        };

        var endpoint = normalized.BaseUrl + "/chat/completions";

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload, JsonOptions), Encoding.UTF8, "application/json"),
        };

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", normalized.ApiKey);

        try
        {
            var sw = Stopwatch.StartNew();
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                debugLog?.Invoke($"OpenAI: HTTP {(int)response.StatusCode}。");
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

            var content = TryExtractContent(doc.RootElement);
            if (string.IsNullOrWhiteSpace(content))
            {
                debugLog?.Invoke("OpenAI: 响应为空。");
                return null;
            }

            var sanitized = SanitizeReply(content);
            if (string.IsNullOrWhiteSpace(sanitized))
            {
                debugLog?.Invoke("OpenAI: 回复净化后为空。");
                return null;
            }

            sw.Stop();
            debugLog?.Invoke($"OpenAI: 请求成功，耗时 {sw.ElapsedMilliseconds}ms。");
            return sanitized;
        }
        catch
        {
            debugLog?.Invoke("OpenAI: 请求异常。");
            return null;
        }
    }

    private static List<object> BuildMessages(string userInput, IReadOnlyList<string> history, string systemPrompt)
    {
        var messages = new List<object>
        {
            new
            {
                role = "system",
                content = systemPrompt,
            },
            new
            {
                role = "system",
                content = OutputGuardPrompt,
            },
        };

        var trimmedHistory = new List<ParsedHistoryLine>();
        foreach (var line in history.TakeLast(10))
        {
            var parsed = ParseHistoryLine(line);
            if (parsed is not null)
            {
                trimmedHistory.Add(parsed);
            }
        }

        foreach (var item in trimmedHistory)
        {
            messages.Add(new
            {
                role = item.Role,
                content = item.Content,
            });
        }

        var lastUser = trimmedHistory.LastOrDefault(x => x.Role == "user")?.Content;
        if (!string.Equals(lastUser, userInput, StringComparison.Ordinal))
        {
            messages.Add(new
            {
                role = "user",
                content = userInput,
            });
        }

        return messages;
    }

    private static ParsedHistoryLine? ParseHistoryLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        var separatorIndex = line.IndexOf('：');
        if (separatorIndex <= 0 || separatorIndex >= line.Length - 1)
        {
            return null;
        }

        var speaker = line[..separatorIndex].Trim();
        var content = line[(separatorIndex + 1)..].Trim();
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        if (string.Equals(speaker, "你", StringComparison.Ordinal))
        {
            return new ParsedHistoryLine("user", content);
        }

        return new ParsedHistoryLine("assistant", content);
    }

    private static string? TryExtractContent(JsonElement root)
    {
        if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
        {
            return null;
        }

        var first = choices[0];

        if (first.TryGetProperty("message", out var message))
        {
            if (message.TryGetProperty("content", out var contentElement))
            {
                if (contentElement.ValueKind == JsonValueKind.String)
                {
                    return contentElement.GetString();
                }

                if (contentElement.ValueKind == JsonValueKind.Array)
                {
                    var parts = new List<string>();
                    foreach (var chunk in contentElement.EnumerateArray())
                    {
                        if (chunk.ValueKind == JsonValueKind.Object
                            && chunk.TryGetProperty("text", out var textElement)
                            && textElement.ValueKind == JsonValueKind.String)
                        {
                            var text = textElement.GetString();
                            if (!string.IsNullOrWhiteSpace(text))
                            {
                                parts.Add(text);
                            }
                        }
                    }

                    return parts.Count == 0 ? null : string.Join("\n", parts);
                }
            }
        }

        if (first.TryGetProperty("text", out var textOnly) && textOnly.ValueKind == JsonValueKind.String)
        {
            return textOnly.GetString();
        }

        return null;
    }

    private static string? SanitizeReply(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var cleaned = ThinkBlockRegex.Replace(raw, string.Empty).Replace("\r", string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return null;
        }

        cleaned = Regex.Replace(cleaned, @"\n{3,}", "\n\n");
        return cleaned;
    }

    private sealed record ParsedHistoryLine(string Role, string Content);
}
