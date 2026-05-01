namespace PetPilot.App.Plugins;

public sealed class InMemoryPluginCapabilityRegistry : IPluginCapabilityRegistry
{
    private readonly List<PluginManifest> _plugins = new();

    public void Register(PluginManifest manifest)
    {
        _plugins.RemoveAll(x => string.Equals(x.Id, manifest.Id, StringComparison.OrdinalIgnoreCase));
        _plugins.Add(manifest);
    }

    public IReadOnlyList<PluginManifest> GetAll()
    {
        return _plugins.AsReadOnly();
    }
}

