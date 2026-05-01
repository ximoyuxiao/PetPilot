namespace PetPilot.Application.Monitoring;

public sealed record RawSystemMetrics(
    DateTimeOffset CapturedAt,
    double CpuUsagePercent,
    double MemoryUsagePercent);
