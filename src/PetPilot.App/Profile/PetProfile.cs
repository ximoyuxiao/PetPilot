using PetPilot.App.Dialogue;

namespace PetPilot.App.Profile;

public sealed record PetProfile(
    PetPersona Persona = PetPersona.Healing,
    int Hunger = 78,
    int Mood = 82,
    int Energy = 72,
    int Coins = 24,
    DateTimeOffset LastUpdatedUtc = default,
    string PetName = "",
    string AppearanceThemeId = "golden",
    bool WearHat = false,
    bool WearScarf = false,
    string HatStyleId = "classic",
    string ScarfStyleId = "classic",
    Dictionary<string, int>? FoodInventory = null,
    List<string>? OwnedItemIds = null,
    string EquippedThemeId = "",
    string EquippedHatStyleId = "",
    string EquippedScarfStyleId = "",
    string CustomAvatarImagePath = "");
