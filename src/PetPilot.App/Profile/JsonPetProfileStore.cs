using System.IO;
using System.Text.Json;

namespace PetPilot.App.Profile;

public sealed class JsonPetProfileStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    private readonly string _filePath;

    public JsonPetProfileStore(string? filePath = null)
    {
        _filePath = filePath ?? BuildDefaultPath();
    }

    public async ValueTask<PetProfile> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_filePath))
        {
            return new PetProfile();
        }

        try
        {
            await using var stream = File.OpenRead(_filePath);
            var profile = await JsonSerializer.DeserializeAsync<PetProfile>(stream, JsonOptions, cancellationToken).ConfigureAwait(false);
            return profile ?? new PetProfile();
        }
        catch
        {
            return new PetProfile();
        }
    }

    public async ValueTask SaveAsync(PetProfile profile, CancellationToken cancellationToken = default)
    {
        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using var stream = File.Create(_filePath);
        await JsonSerializer.SerializeAsync(stream, profile, JsonOptions, cancellationToken).ConfigureAwait(false);
    }

    private static string BuildDefaultPath()
    {
        var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(baseDir, "PetPilot", "pet-profile.json");
    }
}

