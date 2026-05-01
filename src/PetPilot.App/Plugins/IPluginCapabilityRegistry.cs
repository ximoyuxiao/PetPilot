namespace PetPilot.App.Plugins;

public interface IPluginCapabilityRegistry
{
    void Register(PluginManifest manifest);
    IReadOnlyList<PluginManifest> GetAll();
}

