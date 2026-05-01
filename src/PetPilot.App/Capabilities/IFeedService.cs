using PetPilot.App.Capabilities.Models;

namespace PetPilot.App.Capabilities;

public interface IFeedService
{
    FeedOperationResult Feed(int hunger, int mood, int coins);
}

