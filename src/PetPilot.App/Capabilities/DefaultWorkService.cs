using PetPilot.App.Capabilities.Models;
using PetPilot.App.Dialogue;

namespace PetPilot.App.Capabilities;

public sealed class DefaultWorkService : IWorkService
{
    private readonly PetDialogueService _dialogueService;
    private readonly int _workDurationSeconds;
    private readonly int _workStartEnergyCost;
    private readonly int _workStartHungerCost;

    public DefaultWorkService(
        PetDialogueService dialogueService,
        int workDurationSeconds = 24,
        int workStartEnergyCost = 18,
        int workStartHungerCost = 5)
    {
        _dialogueService = dialogueService;
        _workDurationSeconds = workDurationSeconds;
        _workStartEnergyCost = workStartEnergyCost;
        _workStartHungerCost = workStartHungerCost;
    }

    public WorkOperationResult StartWork(bool isWorking, int hunger, int mood, int energy)
    {
        if (isWorking)
        {
            return new WorkOperationResult(
                Success: false,
                IsWorking: true,
                Hunger: hunger,
                Mood: mood,
                Energy: energy,
                WorkRemainingSeconds: 0,
                Message: _dialogueService.CreateWorkBlockedMessage("我已经在打工中啦。"));
        }

        if (energy < _workStartEnergyCost)
        {
            return new WorkOperationResult(
                Success: false,
                IsWorking: false,
                Hunger: hunger,
                Mood: mood,
                Energy: energy,
                WorkRemainingSeconds: 0,
                Message: _dialogueService.CreateWorkBlockedMessage("体力不足，先休息或喂食。"));
        }

        var nextEnergy = Math.Clamp(energy - _workStartEnergyCost, 0, 100);
        var nextHunger = Math.Clamp(hunger - _workStartHungerCost, 0, 100);
        var nextMood = Math.Clamp(mood - 2, 0, 100);

        return new WorkOperationResult(
            Success: true,
            IsWorking: true,
            Hunger: nextHunger,
            Mood: nextMood,
            Energy: nextEnergy,
            WorkRemainingSeconds: _workDurationSeconds,
            Message: _dialogueService.CreateWorkStartedMessage(_workDurationSeconds));
    }
}

