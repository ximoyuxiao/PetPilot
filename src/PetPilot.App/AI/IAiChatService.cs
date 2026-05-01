using PetPilot.App.Settings;

namespace PetPilot.App.AI;

public interface IAiChatService
{
    ValueTask<string?> GenerateReplyAsync(
        string userInput,
        IReadOnlyList<string> history,
        AiChatSettings settings,
        Action<string>? debugLog = null,
        CancellationToken cancellationToken = default);
}
