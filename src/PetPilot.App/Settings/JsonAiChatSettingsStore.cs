using System.IO;
using System.Text.Json;

namespace PetPilot.App.Settings;

public sealed class JsonAiChatSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    private readonly string _filePath;

    public JsonAiChatSettingsStore(string? filePath = null)
    {
        _filePath = filePath ?? BuildDefaultPath();
    }

    public async ValueTask<AiChatSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_filePath))
        {
            return new AiChatSettings().Normalize();
        }

        try
        {
            await using var stream = File.OpenRead(_filePath);
            var settings = await JsonSerializer.DeserializeAsync<AiChatSettings>(stream, JsonOptions, cancellationToken).ConfigureAwait(false);
            return (settings ?? new AiChatSettings()).Normalize();
        }
        catch
        {
            return new AiChatSettings().Normalize();
        }
    }

    public async ValueTask SaveAsync(AiChatSettings settings, CancellationToken cancellationToken = default)
    {
        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using var stream = File.Create(_filePath);
        await JsonSerializer.SerializeAsync(stream, settings.Normalize(), JsonOptions, cancellationToken).ConfigureAwait(false);
    }

    private static string BuildDefaultPath()
    {
        var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(baseDir, "PetPilot", "ai-chat-settings.json");
    }
}
