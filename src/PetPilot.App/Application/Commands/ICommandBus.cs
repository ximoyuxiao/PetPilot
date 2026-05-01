namespace PetPilot.App.Application.Commands;

public interface ICommandBus
{
    void Register<TCommand, TResult>(Func<TCommand, CancellationToken, Task<TResult>> handler)
        where TCommand : IAppCommand<TResult>;

    Task<TResult> SendAsync<TResult>(IAppCommand<TResult> command, CancellationToken cancellationToken = default);
}

