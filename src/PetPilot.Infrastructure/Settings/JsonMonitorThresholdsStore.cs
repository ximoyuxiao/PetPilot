using System.Text.Json;
using PetPilot.Application.Settings;
using PetPilot.Domain.Monitoring;

namespace PetPilot.Infrastructure.Settings;

public sealed class JsonMonitorThresholdsStore : IMonitorThresholdsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    private readonly string _filePath;

    public JsonMonitorThresholdsStore(string? filePath = null)
    {
        _filePath = filePath ?? BuildDefaultPath();
    }

    public async ValueTask<MonitorThresholds> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_filePath))
        {
            return new MonitorThresholds();
        }

        try
        {
            await using var stream = File.OpenRead(_filePath);
            var result = await JsonSerializer.DeserializeAsync<MonitorThresholds>(stream, JsonOptions, cancellationToken).ConfigureAwait(false);
            return result ?? new MonitorThresholds();
        }
        catch
        {
            return new MonitorThresholds();
        }
    }

    public async ValueTask SaveAsync(MonitorThresholds thresholds, CancellationToken cancellationToken = default)
    {
        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using var stream = File.Create(_filePath);
        await JsonSerializer.SerializeAsync(stream, thresholds, JsonOptions, cancellationToken).ConfigureAwait(false);
    }

    private static string BuildDefaultPath()
    {
        var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(baseDir, "PetPilot", "monitor-thresholds.json");
    }
}

