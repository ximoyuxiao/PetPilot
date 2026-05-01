namespace PetPilot.App.Localization;

public interface ILocalizer
{
    string Culture { get; }
    string Get(string key, params object[] args);
}

