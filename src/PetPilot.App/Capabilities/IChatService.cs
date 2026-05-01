using PetPilot.App.Settings;

namespace PetPilot.App.Capabilities;

public interface IChatService
{
    Task<string?> GenerateReplyAsync(
        string userInput,
        IReadOnlyList<string> history,
        AiChatSettings settings,
        Action<string>? debugLog = null,
        CancellationToken cancellationToken = default);
}

