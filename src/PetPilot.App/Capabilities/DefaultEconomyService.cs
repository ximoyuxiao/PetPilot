namespace PetPilot.App.Capabilities;

public sealed class DefaultEconomyService : IEconomyService
{
    public bool TrySpend(int currentCoins, int amount, out int remainingCoins)
    {
        var spend = Math.Max(0, amount);
        if (currentCoins < spend)
        {
            remainingCoins = currentCoins;
            return false;
        }

        remainingCoins = currentCoins - spend;
        return true;
    }

    public int Gain(int currentCoins, int amount)
    {
        return Math.Max(0, currentCoins + Math.Max(0, amount));
    }
}

