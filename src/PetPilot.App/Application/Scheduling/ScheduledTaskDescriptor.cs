namespace PetPilot.App.Application.Scheduling;

public sealed record ScheduledTaskDescriptor(
    string TaskId,
    string Name,
    TimeSpan Interval,
    TaskPolicy Policy);

