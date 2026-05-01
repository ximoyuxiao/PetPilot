namespace PetPilot.App.Application.Commands;

public interface IAppCommand<TResult>
{
    string Name { get; }
}

