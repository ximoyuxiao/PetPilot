namespace PetPilot.App.Capabilities;

public interface IEconomyService
{
    bool TrySpend(int currentCoins, int amount, out int remainingCoins);
    int Gain(int currentCoins, int amount);
}

