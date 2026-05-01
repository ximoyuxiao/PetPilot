using System.Text.Json;

namespace PetPilot.App.AI;

public static class PythonChatActionTypes
{
    public const string Message = "message";
    public const string ToolCall = "tool-call";
    public const string Error = "error";
}

public sealed record PythonChatAction(
    string Action,
    string Source,
    int? LatencyMs,
    string? SessionId = null,
    string? RequestId = null,
    string? Message = null,
    string? Tool = null,
    IReadOnlyDictionary<string, JsonElement>? Arguments = null,
    string? ErrorCode = null,
    string? ErrorMessage = null)
{
    public int GetIntArgument(string name, int defaultValue)
    {
        if (Arguments is null || !Arguments.TryGetValue(name, out var element))
        {
            return defaultValue;
        }

        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var value))
        {
            return value;
        }

        if (element.ValueKind == JsonValueKind.String
            && int.TryParse(element.GetString(), out value))
        {
            return value;
        }

        return defaultValue;
    }

    public string? GetArgumentsJson()
    {
        if (Arguments is null || Arguments.Count == 0)
        {
            return null;
        }

        return JsonSerializer.Serialize(Arguments);
    }
}
