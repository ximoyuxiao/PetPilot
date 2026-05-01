using MediaColor = System.Windows.Media.Color;

namespace PetPilot.App.Appearance;

public sealed record PetAppearanceTheme(
    string Id,
    string DisplayName,
    MediaColor BodyLightColor,
    MediaColor BodyDarkColor,
    MediaColor EarColor,
    MediaColor EarInnerColor,
    MediaColor BlushColor,
    string? AvatarImagePath = null);
