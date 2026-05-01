using System.IO;
using System.Text.Json;

namespace PetPilot.App.Store;

public sealed class DefaultShopCatalogService : IShopCatalogService
{
    private const string CatalogFileName = "catalog.json";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string _storeRoot;
    private readonly List<ShopItem> _items;
    private readonly HashSet<string> _starterOwnedItemIds;

    public DefaultShopCatalogService(string? storeRoot = null)
    {
        _storeRoot = string.IsNullOrWhiteSpace(storeRoot)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PetPilot", "store")
            : storeRoot;

        Directory.CreateDirectory(_storeRoot);
        EnsureCatalogExists();

        _items = LoadItems();
        _starterOwnedItemIds = _items
            .Where(x => x.IsStarterOwned)
            .Select(x => x.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        DefaultFoodItemId = _items.FirstOrDefault(x => x.Type == ShopItemType.Food)?.Id ?? "food_basic";
    }

    public IReadOnlyList<ShopItem> Items => _items;
    public string DefaultFoodItemId { get; }
    public IReadOnlyCollection<string> StarterOwnedItemIds => _starterOwnedItemIds;

    public ShopItem? GetById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        return _items.FirstOrDefault(x => string.Equals(x.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public IReadOnlyList<ShopItem> GetByType(ShopItemType type)
    {
        return _items.Where(x => x.Type == type).ToList();
    }

    private void EnsureCatalogExists()
    {
        var path = Path.Combine(_storeRoot, CatalogFileName);
        if (File.Exists(path))
        {
            return;
        }

        var dto = new CatalogDto
        {
            Items =
            [
                new ShopItemDto
                {
                    Id = "food_basic",
                    Type = "food",
                    DisplayName = "能量饭团",
                    Price = 8,
                    HungerGain = 22,
                    MoodGain = 8,
                    Description = "日常补给，适合常规投喂。",
                    PreviewImagePath = "builtin:food_basic",
                },
                new ShopItemDto
                {
                    Id = "food_fish",
                    Type = "food",
                    DisplayName = "鱼肉便当",
                    Price = 14,
                    HungerGain = 30,
                    MoodGain = 11,
                    Description = "高阶补给，恢复更快。",
                    PreviewImagePath = "builtin:food_fish",
                },
                new ShopItemDto
                {
                    Id = "theme_golden",
                    Type = "theme",
                    DisplayName = "金色团子",
                    Price = 100,
                    TargetStyleId = "golden",
                    IsStarterOwned = true,
                    Description = "基础主题（默认已拥有）。",
                    PreviewImagePath = "builtin:theme_golden",
                },
                new ShopItemDto
                {
                    Id = "theme_mint",
                    Type = "theme",
                    DisplayName = "薄荷团子",
                    Price = 120,
                    TargetStyleId = "mint",
                    Description = "清新薄荷配色主题。",
                    PreviewImagePath = "builtin:theme_mint",
                },
                new ShopItemDto
                {
                    Id = "theme_berry",
                    Type = "theme",
                    DisplayName = "莓果团子",
                    Price = 140,
                    TargetStyleId = "berry",
                    Description = "甜系莓果配色主题。",
                    PreviewImagePath = "builtin:theme_berry",
                },
                new ShopItemDto
                {
                    Id = "hat_classic",
                    Type = "hat",
                    DisplayName = "经典帽子",
                    Price = 70,
                    TargetStyleId = "classic",
                    IsStarterOwned = true,
                    Description = "基础帽子（默认已拥有）。",
                    PreviewImagePath = "builtin:hat_classic",
                },
                new ShopItemDto
                {
                    Id = "hat_sunshine",
                    Type = "hat",
                    DisplayName = "向日葵帽",
                    Price = 95,
                    TargetStyleId = "sunshine",
                    Description = "元气风格帽子。",
                    PreviewImagePath = "builtin:hat_sunshine",
                },
                new ShopItemDto
                {
                    Id = "scarf_classic",
                    Type = "scarf",
                    DisplayName = "经典围巾",
                    Price = 70,
                    TargetStyleId = "classic",
                    IsStarterOwned = true,
                    Description = "基础围巾（默认已拥有）。",
                    PreviewImagePath = "builtin:scarf_classic",
                },
                new ShopItemDto
                {
                    Id = "scarf_forest",
                    Type = "scarf",
                    DisplayName = "森林围巾",
                    Price = 90,
                    TargetStyleId = "forest",
                    Description = "森林系围巾。",
                    PreviewImagePath = "builtin:scarf_forest",
                },
            ],
        };

        var json = JsonSerializer.Serialize(dto, JsonOptions);
        File.WriteAllText(path, json);
    }

    private List<ShopItem> LoadItems()
    {
        try
        {
            var path = Path.Combine(_storeRoot, CatalogFileName);
            var json = File.ReadAllText(path);
            var dto = JsonSerializer.Deserialize<CatalogDto>(json, JsonOptions) ?? new CatalogDto();
            var items = (dto.Items ?? [])
                .Where(x => !string.IsNullOrWhiteSpace(x.Id))
                .Select(x => ToShopItem(x))
                .ToList();

            if (items.Count > 0)
            {
                return items;
            }
        }
        catch
        {
            // fall through
        }

        return
        [
            new ShopItem(
                Id: "food_basic",
                Type: ShopItemType.Food,
                DisplayName: "能量饭团",
                Price: 8,
                HungerGain: 22,
                MoodGain: 8,
                Description: "日常补给，先买后喂。",
                PreviewImagePath: ResolvePreviewImagePath("food_basic", null)),
            new ShopItem(
                Id: "theme_golden",
                Type: ShopItemType.Theme,
                DisplayName: "金色团子",
                Price: 100,
                TargetStyleId: "golden",
                Description: "基础主题（默认已拥有）。",
                IsStarterOwned: true,
                PreviewImagePath: ResolvePreviewImagePath("theme_golden", null)),
            new ShopItem(
                Id: "hat_classic",
                Type: ShopItemType.Hat,
                DisplayName: "经典帽子",
                Price: 70,
                TargetStyleId: "classic",
                Description: "基础帽子（默认已拥有）。",
                IsStarterOwned: true,
                PreviewImagePath: ResolvePreviewImagePath("hat_classic", null)),
            new ShopItem(
                Id: "scarf_classic",
                Type: ShopItemType.Scarf,
                DisplayName: "经典围巾",
                Price: 70,
                TargetStyleId: "classic",
                Description: "基础围巾（默认已拥有）。",
                IsStarterOwned: true,
                PreviewImagePath: ResolvePreviewImagePath("scarf_classic", null)),
        ];
    }

    private ShopItem ToShopItem(ShopItemDto dto)
    {
        var itemId = dto.Id?.Trim() ?? string.Empty;
        return new ShopItem(
            Id: itemId,
            Type: ParseType(dto.Type),
            DisplayName: string.IsNullOrWhiteSpace(dto.DisplayName) ? itemId : dto.DisplayName.Trim(),
            Price: Math.Max(0, dto.Price),
            TargetStyleId: string.IsNullOrWhiteSpace(dto.TargetStyleId) ? null : dto.TargetStyleId.Trim(),
            HungerGain: Math.Max(0, dto.HungerGain),
            MoodGain: Math.Max(0, dto.MoodGain),
            Description: dto.Description?.Trim() ?? string.Empty,
            IsStarterOwned: dto.IsStarterOwned,
            PreviewImagePath: ResolvePreviewImagePath(itemId, dto.PreviewImagePath));
    }

    private string ResolvePreviewImagePath(string itemId, string? rawPath)
    {
        var normalizedId = (itemId ?? string.Empty).Trim();
        var candidate = (rawPath ?? string.Empty).Trim();

        if (!string.IsNullOrWhiteSpace(candidate))
        {
            if (candidate.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase))
            {
                var mappedId = candidate[8..].Trim();
                return ResolveBuiltinPreviewPath(string.IsNullOrWhiteSpace(mappedId) ? normalizedId : mappedId);
            }

            if (Path.IsPathRooted(candidate) && File.Exists(candidate))
            {
                return candidate;
            }

            var inStore = Path.GetFullPath(Path.Combine(_storeRoot, candidate));
            if (File.Exists(inStore))
            {
                return inStore;
            }

            var inApp = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, candidate));
            if (File.Exists(inApp))
            {
                return inApp;
            }
        }

        return ResolveBuiltinPreviewPath(normalizedId);
    }

    private static string ResolveBuiltinPreviewPath(string itemId)
    {
        var normalized = (itemId ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return string.Empty;
        }

        var full = Path.Combine(AppContext.BaseDirectory, "Assets", "shop-previews", $"{normalized}.png");
        return File.Exists(full) ? full : string.Empty;
    }

    private static ShopItemType ParseType(string? type)
    {
        return type?.Trim().ToLowerInvariant() switch
        {
            "food" => ShopItemType.Food,
            "theme" => ShopItemType.Theme,
            "hat" => ShopItemType.Hat,
            "scarf" => ShopItemType.Scarf,
            _ => ShopItemType.Food,
        };
    }

    private sealed class CatalogDto
    {
        public List<ShopItemDto>? Items { get; init; }
    }

    private sealed class ShopItemDto
    {
        public string? Id { get; init; }
        public string? Type { get; init; }
        public string? DisplayName { get; init; }
        public int Price { get; init; }
        public string? TargetStyleId { get; init; }
        public int HungerGain { get; init; }
        public int MoodGain { get; init; }
        public string? Description { get; init; }
        public bool IsStarterOwned { get; init; }
        public string? PreviewImagePath { get; init; }
    }
}
