using System.IO;
using System.Text.Json;
using MediaColor = System.Windows.Media.Color;

namespace PetPilot.App.Appearance;

public sealed class DefaultPetAppearanceService : IPetAppearanceService
{
    private const string CatalogFileName = "catalog.json";
    private const string DefaultAvatarRelativePath = "Assets/avatar_blue_chibi.png";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string _appearanceRoot;
    private readonly List<PetAppearanceTheme> _themes;
    private readonly List<PetWearableStyle> _hatStyles;
    private readonly List<PetWearableStyle> _scarfStyles;

    public DefaultPetAppearanceService(string? appearanceRoot = null)
    {
        _appearanceRoot = string.IsNullOrWhiteSpace(appearanceRoot)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PetPilot", "appearance")
            : appearanceRoot;

        Directory.CreateDirectory(_appearanceRoot);
        EnsureCatalogFileExists();

        var catalog = LoadCatalog();
        _themes = catalog.themes;
        _hatStyles = catalog.hatStyles;
        _scarfStyles = catalog.scarfStyles;
    }

    public IReadOnlyList<PetAppearanceTheme> Themes => _themes;
    public IReadOnlyList<PetWearableStyle> HatStyles => _hatStyles;
    public IReadOnlyList<PetWearableStyle> ScarfStyles => _scarfStyles;

    public PetAppearanceTheme GetById(string? id)
    {
        return ResolveById(_themes, id, x => x.Id);
    }

    public PetAppearanceTheme GetNext(string? currentId)
    {
        return ResolveNext(_themes, currentId, x => x.Id);
    }

    public PetWearableStyle GetHatStyleById(string? id)
    {
        return ResolveById(_hatStyles, id, x => x.Id);
    }

    public PetWearableStyle GetNextHatStyle(string? currentId)
    {
        return ResolveNext(_hatStyles, currentId, x => x.Id);
    }

    public PetWearableStyle GetScarfStyleById(string? id)
    {
        return ResolveById(_scarfStyles, id, x => x.Id);
    }

    public PetWearableStyle GetNextScarfStyle(string? currentId)
    {
        return ResolveNext(_scarfStyles, currentId, x => x.Id);
    }

    private static T ResolveById<T>(IReadOnlyList<T> items, string? id, Func<T, string> idSelector)
    {
        if (items.Count == 0)
        {
            throw new InvalidOperationException("Appearance catalog is empty.");
        }

        if (string.IsNullOrWhiteSpace(id))
        {
            return items[0];
        }

        return items.FirstOrDefault(item => string.Equals(idSelector(item), id, StringComparison.OrdinalIgnoreCase))
            ?? items[0];
    }

    private static T ResolveNext<T>(IReadOnlyList<T> items, string? currentId, Func<T, string> idSelector)
    {
        if (items.Count == 0)
        {
            throw new InvalidOperationException("Appearance catalog is empty.");
        }

        var current = ResolveById(items, currentId, idSelector);
        var index = -1;
        for (var i = 0; i < items.Count; i++)
        {
            if (EqualityComparer<T>.Default.Equals(items[i], current))
            {
                index = i;
                break;
            }
        }

        if (index < 0)
        {
            return items[0];
        }

        return items[(index + 1) % items.Count];
    }

    private void EnsureCatalogFileExists()
    {
        var path = Path.Combine(_appearanceRoot, CatalogFileName);
        if (File.Exists(path))
        {
            return;
        }

        var defaultCatalog = new CatalogDto
        {
            Themes =
            [
                new ThemeDto
                {
                    Id = "golden",
                    DisplayName = "金色团子",
                    BodyLight = "#FFD9A8",
                    BodyDark = "#E9AB66",
                    Ear = "#E9AB66",
                    EarInner = "#FFE4C4",
                    Blush = "#66F472B6",
                    AvatarImagePath = DefaultAvatarRelativePath,
                },
                new ThemeDto
                {
                    Id = "mint",
                    DisplayName = "薄荷团子",
                    BodyLight = "#CCF3E5",
                    BodyDark = "#7DC7B1",
                    Ear = "#7DC7B1",
                    EarInner = "#E7FFF5",
                    Blush = "#66FF8CA1",
                    AvatarImagePath = "",
                },
                new ThemeDto
                {
                    Id = "berry",
                    DisplayName = "莓果团子",
                    BodyLight = "#FFCDD8",
                    BodyDark = "#E088A0",
                    Ear = "#E088A0",
                    EarInner = "#FFE6EE",
                    Blush = "#66C04A7B",
                    AvatarImagePath = "",
                },
            ],
            HatStyles =
            [
                new WearableStyleDto
                {
                    Id = "classic",
                    DisplayName = "经典帽",
                    Primary = "#1D4ED8",
                    Secondary = "#2563EB",
                    Accent = "#93C5FD",
                },
                new WearableStyleDto
                {
                    Id = "sunshine",
                    DisplayName = "向日葵帽",
                    Primary = "#F59E0B",
                    Secondary = "#FBBF24",
                    Accent = "#FEF3C7",
                },
            ],
            ScarfStyles =
            [
                new WearableStyleDto
                {
                    Id = "classic",
                    DisplayName = "经典围巾",
                    Primary = "#EC4899",
                    Secondary = "#DB2777",
                    Accent = "#FBCFE8",
                },
                new WearableStyleDto
                {
                    Id = "forest",
                    DisplayName = "森林围巾",
                    Primary = "#10B981",
                    Secondary = "#059669",
                    Accent = "#A7F3D0",
                },
            ],
        };

        var json = JsonSerializer.Serialize(defaultCatalog, JsonOptions);
        File.WriteAllText(path, json);
    }

    private (List<PetAppearanceTheme> themes, List<PetWearableStyle> hatStyles, List<PetWearableStyle> scarfStyles) LoadCatalog()
    {
        var path = Path.Combine(_appearanceRoot, CatalogFileName);
        try
        {
            var json = File.ReadAllText(path);
            var dto = JsonSerializer.Deserialize<CatalogDto>(json, JsonOptions) ?? new CatalogDto();

            var themes = (dto.Themes ?? [])
                .Where(x => !string.IsNullOrWhiteSpace(x.Id))
                .Select(ToTheme)
                .ToList();

            var hats = (dto.HatStyles ?? [])
                .Where(x => !string.IsNullOrWhiteSpace(x.Id))
                .Select(ToWearableStyle)
                .ToList();

            var scarfs = (dto.ScarfStyles ?? [])
                .Where(x => !string.IsNullOrWhiteSpace(x.Id))
                .Select(ToWearableStyle)
                .ToList();

            if (themes.Count == 0)
            {
                themes.Add(FallbackTheme());
            }

            if (hats.Count == 0)
            {
                hats.Add(FallbackHatStyle());
            }

            if (scarfs.Count == 0)
            {
                scarfs.Add(FallbackScarfStyle());
            }

            return (themes, hats, scarfs);
        }
        catch
        {
            return
            (
                [FallbackTheme()],
                [FallbackHatStyle()],
                [FallbackScarfStyle()]
            );
        }
    }

    private PetAppearanceTheme ToTheme(ThemeDto dto)
    {
        var id = dto.Id?.Trim() ?? "default";
        var avatarPath = ResolveAvatarPath(dto.AvatarImagePath);
        if (avatarPath is null && string.Equals(id, "golden", StringComparison.OrdinalIgnoreCase))
        {
            avatarPath = ResolveAvatarPath(DefaultAvatarRelativePath);
        }

        return new PetAppearanceTheme(
            Id: id,
            DisplayName: string.IsNullOrWhiteSpace(dto.DisplayName) ? "榛樿鐨偆" : dto.DisplayName.Trim(),
            BodyLightColor: ParseColor(dto.BodyLight, MediaColor.FromRgb(0xFF, 0xD9, 0xA8)),
            BodyDarkColor: ParseColor(dto.BodyDark, MediaColor.FromRgb(0xE9, 0xAB, 0x66)),
            EarColor: ParseColor(dto.Ear, MediaColor.FromRgb(0xE9, 0xAB, 0x66)),
            EarInnerColor: ParseColor(dto.EarInner, MediaColor.FromRgb(0xFF, 0xE4, 0xC4)),
            BlushColor: ParseColor(dto.Blush, MediaColor.FromArgb(0x66, 0xF4, 0x72, 0xB6)),
            AvatarImagePath: avatarPath);
    }

    private PetWearableStyle ToWearableStyle(WearableStyleDto dto)
    {
        return new PetWearableStyle(
            Id: dto.Id?.Trim() ?? "default",
            DisplayName: string.IsNullOrWhiteSpace(dto.DisplayName) ? "榛樿娆惧紡" : dto.DisplayName.Trim(),
            PrimaryColor: ParseColor(dto.Primary, MediaColor.FromRgb(0x1D, 0x4E, 0xD8)),
            SecondaryColor: ParseColor(dto.Secondary, MediaColor.FromRgb(0x25, 0x63, 0xEB)),
            AccentColor: ParseColor(dto.Accent, MediaColor.FromRgb(0x93, 0xC5, 0xFD)));
    }

    private string? ResolveAvatarPath(string? avatarImagePath)
    {
        if (string.IsNullOrWhiteSpace(avatarImagePath))
        {
            return null;
        }

        var trimmed = avatarImagePath.Trim();
        if (Path.IsPathRooted(trimmed))
        {
            return File.Exists(trimmed) ? trimmed : null;
        }

        var localAppearancePath = Path.Combine(_appearanceRoot, trimmed);
        if (File.Exists(localAppearancePath))
        {
            return localAppearancePath;
        }

        var appBasePath = Path.Combine(AppContext.BaseDirectory, trimmed);
        return File.Exists(appBasePath) ? appBasePath : null;
    }

    private static MediaColor ParseColor(string? color, MediaColor fallback)
    {
        if (string.IsNullOrWhiteSpace(color))
        {
            return fallback;
        }

        var text = color.Trim();
        if (!text.StartsWith('#'))
        {
            text = "#" + text;
        }

        try
        {
            if (text.Length == 7)
            {
                var r = Convert.ToByte(text.Substring(1, 2), 16);
                var g = Convert.ToByte(text.Substring(3, 2), 16);
                var b = Convert.ToByte(text.Substring(5, 2), 16);
                return MediaColor.FromRgb(r, g, b);
            }

            if (text.Length == 9)
            {
                var a = Convert.ToByte(text.Substring(1, 2), 16);
                var r = Convert.ToByte(text.Substring(3, 2), 16);
                var g = Convert.ToByte(text.Substring(5, 2), 16);
                var b = Convert.ToByte(text.Substring(7, 2), 16);
                return MediaColor.FromArgb(a, r, g, b);
            }
        }
        catch
        {
            return fallback;
        }

        return fallback;
    }

    private static PetAppearanceTheme FallbackTheme()
    {
        return new PetAppearanceTheme(
            Id: "fallback",
            DisplayName: "榛樿鐨偆",
            BodyLightColor: MediaColor.FromRgb(0xFF, 0xD9, 0xA8),
            BodyDarkColor: MediaColor.FromRgb(0xE9, 0xAB, 0x66),
            EarColor: MediaColor.FromRgb(0xE9, 0xAB, 0x66),
            EarInnerColor: MediaColor.FromRgb(0xFF, 0xE4, 0xC4),
            BlushColor: MediaColor.FromArgb(0x66, 0xF4, 0x72, 0xB6));
    }

    private static PetWearableStyle FallbackHatStyle()
    {
        return new PetWearableStyle(
            Id: "fallback-hat",
            DisplayName: "榛樿甯藉瓙",
            PrimaryColor: MediaColor.FromRgb(0x1D, 0x4E, 0xD8),
            SecondaryColor: MediaColor.FromRgb(0x25, 0x63, 0xEB),
            AccentColor: MediaColor.FromRgb(0x93, 0xC5, 0xFD));
    }

    private static PetWearableStyle FallbackScarfStyle()
    {
        return new PetWearableStyle(
            Id: "fallback-scarf",
            DisplayName: "榛樿鍥村肪",
            PrimaryColor: MediaColor.FromRgb(0xEC, 0x48, 0x99),
            SecondaryColor: MediaColor.FromRgb(0xDB, 0x27, 0x77),
            AccentColor: MediaColor.FromRgb(0xFB, 0xCF, 0xE8));
    }

    private sealed class CatalogDto
    {
        public List<ThemeDto>? Themes { get; init; }
        public List<WearableStyleDto>? HatStyles { get; init; }
        public List<WearableStyleDto>? ScarfStyles { get; init; }
    }

    private sealed class ThemeDto
    {
        public string? Id { get; init; }
        public string? DisplayName { get; init; }
        public string? BodyLight { get; init; }
        public string? BodyDark { get; init; }
        public string? Ear { get; init; }
        public string? EarInner { get; init; }
        public string? Blush { get; init; }
        public string? AvatarImagePath { get; init; }
    }

    private sealed class WearableStyleDto
    {
        public string? Id { get; init; }
        public string? DisplayName { get; init; }
        public string? Primary { get; init; }
        public string? Secondary { get; init; }
        public string? Accent { get; init; }
    }
}


