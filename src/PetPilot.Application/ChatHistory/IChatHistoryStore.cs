namespace PetPilot.Application.ChatHistory;

public interface IChatHistoryStore
{
    ValueTask<IReadOnlyList<ChatHistoryMessage>> LoadTimelineAsync(
        string clientId,
        CancellationToken cancellationToken = default);

    ValueTask<IReadOnlyList<ChatHistoryMessage>> LoadRecentAsync(
        string clientId,
        int take,
        CancellationToken cancellationToken = default);

    ValueTask AppendAsync(
        ChatHistoryWriteRequest request,
        CancellationToken cancellationToken = default);

    ValueTask<bool> TryUpdateLastFailedAssistantAsync(
        string clientId,
        ChatHistoryAssistantUpdateRequest request,
        CancellationToken cancellationToken = default);
}
