namespace PetPilot.App.Plugins;

public interface IPluginHost : IAsyncDisposable
{
    IReadOnlyList<PluginManifest> Plugins { get; }
    Task InitializeAsync(CancellationToken cancellationToken = default);
}

