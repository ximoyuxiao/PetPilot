namespace PetPilot.App.Plugins;

public sealed record PluginManifest(
    string Id,
    string Name,
    string Version,
    string Entry,
    IReadOnlyList<string> Capabilities,
    IReadOnlyList<string> UiExtensions,
    string MinAppVersion,
    string RootDirectory);

