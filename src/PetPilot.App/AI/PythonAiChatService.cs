using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using PetPilot.App.Settings;

namespace PetPilot.App.AI;

public sealed class PythonAiChatService : IAiChatService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _httpClient;

    public PythonAiChatService(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(35),
        };
    }

    public ValueTask<string?> GenerateReplyAsync(
        string userInput,
        IReadOnlyList<string> history,
        AiChatSettings settings,
        Action<string>? debugLog = null,
        CancellationToken cancellationToken = default)
    {
        return GenerateReplyAsync(
            userInput,
            history,
            settings,
            debugLog,
            cancellationToken,
            clientId: null,
            sessionId: null);
    }

    public async ValueTask<string?> GenerateReplyAsync(
        string userInput,
        IReadOnlyList<string> history,
        AiChatSettings settings,
        Action<string>? debugLog = null,
        CancellationToken cancellationToken = default,
        string? clientId = null,
        string? sessionId = null)
    {
        var action = await GenerateActionAsync(
            userInput,
            history,
            settings,
            debugLog: debugLog,
            cancellationToken: cancellationToken,
            clientId: clientId,
            sessionId: sessionId);
        if (action is null || !string.Equals(action.Action, PythonChatActionTypes.Message, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var message = action.Message?.Trim();
        return string.IsNullOrWhiteSpace(message) ? null : message;
    }

    public async ValueTask<PythonChatAction?> GenerateActionAsync(
        string userInput,
        IReadOnlyList<string> history,
        AiChatSettings settings,
        Action<string>? debugLog = null,
        CancellationToken cancellationToken = default,
        string? clientId = null,
        string? sessionId = null)
    {
        var normalized = settings.Normalize();
        if (!normalized.Enabled)
        {
            debugLog?.Invoke("PythonService: AI 已关闭。");
            return null;
        }

        if (string.IsNullOrWhiteSpace(normalized.PythonServiceUrl))
        {
            debugLog?.Invoke("PythonService: 服务地址为空。");
            return null;
        }

        var endpoint = normalized.PythonServiceUrl.TrimEnd('/') + "/chat";
        var payload = new
        {
            user_input = userInput,
            history,
            system_prompt = normalized.SystemPrompt,
            model = normalized.Model,
            temperature = normalized.Temperature,
            upstream_base_url = normalized.BaseUrl,
            upstream_api_key = normalized.ApiKey,
            timeout_seconds = normalized.CommandTimeoutSeconds,
            client_id = string.IsNullOrWhiteSpace(clientId) ? null : clientId,
            session_id = string.IsNullOrWhiteSpace(sessionId) ? null : sessionId,
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload, JsonOptions), Encoding.UTF8, "application/json"),
        };

        if (!string.IsNullOrWhiteSpace(normalized.PythonServiceToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", normalized.PythonServiceToken);
        }

        try
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                debugLog?.Invoke($"PythonService: HTTP {(int)response.StatusCode}。");
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var root = doc.RootElement;

            if (!root.TryGetProperty("action", out var actionElement) || actionElement.ValueKind != JsonValueKind.String)
            {
                debugLog?.Invoke("PythonService: 响应缺少 action 字段。");
                return null;
            }

            var action = actionElement.GetString()?.Trim() ?? PythonChatActionTypes.Error;
            var source = root.TryGetProperty("source", out var sourceElement) && sourceElement.ValueKind == JsonValueKind.String
                ? sourceElement.GetString() ?? "unknown"
                : "unknown";
            var latency = root.TryGetProperty("latency_ms", out var latencyElement) && latencyElement.TryGetInt32(out var latencyMs)
                ? latencyMs
                : -1;
            var responseSessionId = root.TryGetProperty("session_id", out var sessionIdElement) && sessionIdElement.ValueKind == JsonValueKind.String
                ? sessionIdElement.GetString()
                : null;
            var requestId = root.TryGetProperty("request_id", out var requestIdElement) && requestIdElement.ValueKind == JsonValueKind.String
                ? requestIdElement.GetString()
                : null;

            Dictionary<string, JsonElement>? arguments = null;
            if (root.TryGetProperty("arguments", out var argumentsElement) && argumentsElement.ValueKind == JsonValueKind.Object)
            {
                arguments = argumentsElement
                    .EnumerateObject()
                    .ToDictionary(
                        x => x.Name,
                        x => x.Value.Clone(),
                        StringComparer.OrdinalIgnoreCase);
            }

            debugLog?.Invoke(latency >= 0
                ? $"PythonService: 请求成功，action={action}，source={source}，latency={latency}ms。"
                : $"PythonService: 请求成功，action={action}，source={source}。");

            if (string.Equals(action, PythonChatActionTypes.Message, StringComparison.OrdinalIgnoreCase))
            {
                var message = root.TryGetProperty("message", out var messageElement) && messageElement.ValueKind == JsonValueKind.String
                    ? messageElement.GetString()
                    : null;
                return new PythonChatAction(
                    PythonChatActionTypes.Message,
                    source,
                    latency >= 0 ? latency : null,
                    SessionId: responseSessionId,
                    RequestId: requestId,
                    Message: message);
            }

            if (string.Equals(action, PythonChatActionTypes.ToolCall, StringComparison.OrdinalIgnoreCase))
            {
                var tool = root.TryGetProperty("tool", out var toolElement) && toolElement.ValueKind == JsonValueKind.String
                    ? toolElement.GetString()
                    : null;
                return new PythonChatAction(
                    PythonChatActionTypes.ToolCall,
                    source,
                    latency >= 0 ? latency : null,
                    SessionId: responseSessionId,
                    RequestId: requestId,
                    Tool: tool,
                    Arguments: arguments);
            }

            var errorCode = root.TryGetProperty("error_code", out var errorCodeElement) && errorCodeElement.ValueKind == JsonValueKind.String
                ? errorCodeElement.GetString()
                : "upstream_error";
            var errorMessage = root.TryGetProperty("error_message", out var errorMessageElement) && errorMessageElement.ValueKind == JsonValueKind.String
                ? errorMessageElement.GetString()
                : "Python service returned an error action.";
            return new PythonChatAction(
                PythonChatActionTypes.Error,
                source,
                latency >= 0 ? latency : null,
                SessionId: responseSessionId,
                RequestId: requestId,
                ErrorCode: errorCode,
                ErrorMessage: errorMessage);
        }
        catch (Exception ex)
        {
            debugLog?.Invoke("PythonService: 请求异常：" + ex.Message);
            return null;
        }
    }
}
