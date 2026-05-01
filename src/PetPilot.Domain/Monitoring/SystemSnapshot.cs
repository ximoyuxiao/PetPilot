namespace PetPilot.Domain.Monitoring;

public sealed record SystemSnapshot(
    DateTimeOffset CapturedAt,
    double CpuUsagePercent,
    double MemoryUsagePercent,
    MonitorAlertLevel AlertLevel,
    string HintMessage);
