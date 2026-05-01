namespace PetPilot.Domain.Monitoring;

public sealed record MonitorThresholds(
    double CpuWarningPercent = 70,
    double CpuCriticalPercent = 85,
    double MemoryWarningPercent = 75,
    double MemoryCriticalPercent = 90)
{
    public MonitorAlertLevel Evaluate(double cpuUsagePercent, double memoryUsagePercent)
    {
        if (cpuUsagePercent >= CpuCriticalPercent || memoryUsagePercent >= MemoryCriticalPercent)
        {
            return MonitorAlertLevel.Critical;
        }

        if (cpuUsagePercent >= CpuWarningPercent || memoryUsagePercent >= MemoryWarningPercent)
        {
            return MonitorAlertLevel.Warning;
        }

        return MonitorAlertLevel.Normal;
    }

    public string BuildHint(double cpuUsagePercent, double memoryUsagePercent)
    {
        var level = Evaluate(cpuUsagePercent, memoryUsagePercent);

        return level switch
        {
            MonitorAlertLevel.Critical => "系统负载偏高，建议关闭高占用程序。",
            MonitorAlertLevel.Warning => "系统有点忙，可以稍后清理后台任务。",
            _ => "一切运行良好。",
        };
    }
}
