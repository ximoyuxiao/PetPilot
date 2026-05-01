using MediaColor = System.Windows.Media.Color;

namespace PetPilot.App.Appearance;

public sealed record PetWearableStyle(
    string Id,
    string DisplayName,
    MediaColor PrimaryColor,
    MediaColor SecondaryColor,
    MediaColor AccentColor);
