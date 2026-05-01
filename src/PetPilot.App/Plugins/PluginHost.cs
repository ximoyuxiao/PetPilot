using System.IO;
using System.Text.Json;
using PetPilot.App.Application.Tracing;

namespace PetPilot.App.Plugins;

public sealed class PluginHost : IPluginHost
{
    private readonly List<IPluginProcess> _processes = new();
    private readonly IPluginCapabilityRegistry _registry;
    private readonly ITraceSink _traceSink;
    private readonly string _pluginRoot;
    private readonly bool _enabled;

    public PluginHost(
        IPluginCapabilityRegistry registry,
        ITraceSink traceSink,
        string? pluginRoot = null,
        bool enabled = true)
    {
        _registry = registry;
        _traceSink = traceSink;
        _enabled = enabled;
        _pluginRoot = string.IsNullOrWhiteSpace(pluginRoot)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PetPilot", "plugins")
            : pluginRoot;
    }

    public IReadOnlyList<PluginManifest> Plugins => _registry.GetAll();

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (!_enabled)
        {
            return;
        }

        Directory.CreateDirectory(_pluginRoot);
        var manifests = LoadManifests(_pluginRoot);
        foreach (var manifest in manifests)
        {
            _registry.Register(manifest);
            var process = new PluginProcess(manifest);
            _processes.Add(process);
            _ = await process.StartAsync(cancellationToken);
        }

        await _traceSink.WriteAsync(new TraceEvent(
            TimestampUtc: DateTimeOffset.UtcNow,
            TraceId: Guid.NewGuid().ToString("N"),
            SpanId: Guid.NewGuid().ToString("N")[..16],
            ParentSpanId: null,
            Stage: "plugin.initialize",
            Component: "PluginHost",
            Action: "initialize",
            DurationMs: null,
            Status: TraceStatus.Ok,
            Error: null,
            Metadata: new Dictionary<string, string>
            {
                ["plugin_count"] = manifests.Count.ToString(),
                ["plugin_root"] = _pluginRoot,
            }), cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var process in _processes)
        {
            await process.DisposeAsync();
        }

        _processes.Clear();
    }

    private static List<PluginManifest> LoadManifests(string pluginRoot)
    {
        var result = new List<PluginManifest>();
        var manifestPaths = Directory.GetFiles(pluginRoot, "plugin.json", SearchOption.AllDirectories);
        foreach (var path in manifestPaths)
        {
            try
            {
                var json = File.ReadAllText(path);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                var id = root.TryGetProperty("id", out var idProp) ? idProp.GetString() ?? string.Empty : string.Empty;
                var name = root.TryGetProperty("name", out var nameProp) ? nameProp.GetString() ?? id : id;
                var version = root.TryGetProperty("version", out var versionProp) ? versionProp.GetString() ?? "0.0.0" : "0.0.0";
                var entry = root.TryGetProperty("entry", out var entryProp) ? entryProp.GetString() ?? string.Empty : string.Empty;
                var minAppVersion = root.TryGetProperty("min_app_version", out var minProp) ? minProp.GetString() ?? "0.0.0" : "0.0.0";

                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(entry))
                {
                    continue;
                }

                var capabilities = root.TryGetProperty("capabilities", out var capProp) && capProp.ValueKind == JsonValueKind.Array
                    ? capProp.EnumerateArray().Select(x => x.GetString() ?? string.Empty).Where(x => !string.IsNullOrWhiteSpace(x)).ToArray()
                    : Array.Empty<string>();

                var uiExtensions = root.TryGetProperty("ui_extensions", out var uiProp) && uiProp.ValueKind == JsonValueKind.Array
                    ? uiProp.EnumerateArray().Select(x => x.GetString() ?? string.Empty).Where(x => !string.IsNullOrWhiteSpace(x)).ToArray()
                    : Array.Empty<string>();

                result.Add(new PluginManifest(
                    Id: id,
                    Name: name,
                    Version: version,
                    Entry: entry,
                    Capabilities: capabilities,
                    UiExtensions: uiExtensions,
                    MinAppVersion: minAppVersion,
                    RootDirectory: Path.GetDirectoryName(path) ?? pluginRoot));
            }
            catch
            {
                // Ignore malformed plugin manifest.
            }
        }

        return result;
    }
}
