namespace PetPilot.App.Application.Commands;

public sealed record FeedPetCommand() : IAppCommand<string>
{
    public string Name => "pet.feed";
}

public sealed record PetPetCommand() : IAppCommand<string>
{
    public string Name => "pet.petting";
}

public sealed record StartWorkCommand() : IAppCommand<string>
{
    public string Name => "pet.work.start";
}

public sealed record ShowSystemStatusCommand() : IAppCommand<string>
{
    public string Name => "system.status.show";
}

public sealed record ShowTopProcessesCommand(int Count = 3) : IAppCommand<string>
{
    public string Name => "process.top.show";
}

public sealed record ScanSuspiciousProcessesCommand() : IAppCommand<string>
{
    public string Name => "process.security.scan";
}

public sealed record RefreshProcessesCommand() : IAppCommand<bool>
{
    public string Name => "process.refresh";
}
