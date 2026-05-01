using PetPilot.App.Capabilities.Models;
using PetPilot.App.Dialogue;

namespace PetPilot.App.Capabilities;

public sealed class DefaultFeedService : IFeedService
{
    private readonly IEconomyService _economyService;
    private readonly PetDialogueService _dialogueService;
    private readonly int _feedCost;
    private readonly int _feedHungerGain;
    private readonly int _feedMoodGain;

    public DefaultFeedService(
        IEconomyService economyService,
        PetDialogueService dialogueService,
        int feedCost = 6,
        int feedHungerGain = 22,
        int feedMoodGain = 8)
    {
        _economyService = economyService;
        _dialogueService = dialogueService;
        _feedCost = feedCost;
        _feedHungerGain = feedHungerGain;
        _feedMoodGain = feedMoodGain;
    }

    public FeedOperationResult Feed(int hunger, int mood, int coins)
    {
        if (!_economyService.TrySpend(coins, _feedCost, out var remaining))
        {
            return new FeedOperationResult(
                Success: false,
                Hunger: hunger,
                Mood: mood,
                Coins: coins,
                Message: _dialogueService.CreateFeedBlockedMessage(coins));
        }

        var nextHunger = Math.Clamp(hunger + _feedHungerGain, 0, 100);
        var nextMood = Math.Clamp(mood + _feedMoodGain, 0, 100);

        return new FeedOperationResult(
            Success: true,
            Hunger: nextHunger,
            Mood: nextMood,
            Coins: remaining,
            Message: _dialogueService.CreateFeedMessage(nextHunger, remaining));
    }
}

