namespace PetPilot.App.Plugins;

public interface IPluginProcess : IAsyncDisposable
{
    PluginManifest Manifest { get; }
    bool IsRunning { get; }
    Task<bool> StartAsync(CancellationToken cancellationToken = default);
    Task<string?> RequestAsync(string method, object? @params, CancellationToken cancellationToken = default);
}

