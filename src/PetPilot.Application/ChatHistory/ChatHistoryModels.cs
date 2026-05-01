namespace PetPilot.Application.ChatHistory;

public static class ChatHistoryRoles
{
    public const string User = "user";
    public const string Assistant = "assistant";
}

public sealed record ChatHistoryMessage(
    long Id,
    string ClientId,
    string Role,
    string Content,
    DateTimeOffset CreatedAtUtc,
    string? RequestId = null,
    string? Action = null,
    string? Tool = null,
    string? ArgumentsJson = null,
    string? ErrorCode = null,
    string? ErrorMessage = null);

public sealed record ChatHistoryWriteRequest(
    string ClientId,
    string Role,
    string Content,
    DateTimeOffset? CreatedAtUtc = null,
    string? RequestId = null,
    string? Action = null,
    string? Tool = null,
    string? ArgumentsJson = null,
    string? ErrorCode = null,
    string? ErrorMessage = null);

public sealed record ChatHistoryAssistantUpdateRequest(
    string Content,
    string? RequestId = null,
    string? Action = null,
    string? Tool = null,
    string? ArgumentsJson = null,
    string? ErrorCode = null,
    string? ErrorMessage = null);
