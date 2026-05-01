namespace PetPilot.App.Application.Scheduling;

public interface IScheduler
{
    Task RegisterAsync(ScheduledTaskDescriptor descriptor, CancellationToken cancellationToken = default);
    Task UnregisterAsync(string taskId, CancellationToken cancellationToken = default);
}

