namespace PetPilot.App.Appearance;

public interface IPetAppearanceService
{
    IReadOnlyList<PetAppearanceTheme> Themes { get; }
    IReadOnlyList<PetWearableStyle> HatStyles { get; }
    IReadOnlyList<PetWearableStyle> ScarfStyles { get; }
    PetAppearanceTheme GetById(string? id);
    PetAppearanceTheme GetNext(string? currentId);
    PetWearableStyle GetHatStyleById(string? id);
    PetWearableStyle GetNextHatStyle(string? currentId);
    PetWearableStyle GetScarfStyleById(string? id);
    PetWearableStyle GetNextScarfStyle(string? currentId);
}
