using PetPilot.App.Capabilities.Models;

namespace PetPilot.App.Capabilities;

public interface IWorkService
{
    WorkOperationResult StartWork(bool isWorking, int hunger, int mood, int energy);
}

