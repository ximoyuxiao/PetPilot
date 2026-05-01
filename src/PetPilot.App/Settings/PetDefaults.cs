namespace PetPilot.App.Settings;

public static class PetDefaults
{
    private const string FallbackPetName = "PetPilot";

    public static string DefaultPetName
    {
        get
        {
            var configured = Environment.GetEnvironmentVariable("PETPILOT_DEFAULT_PET_NAME");
            return string.IsNullOrWhiteSpace(configured) ? FallbackPetName : configured.Trim();
        }
    }
}
