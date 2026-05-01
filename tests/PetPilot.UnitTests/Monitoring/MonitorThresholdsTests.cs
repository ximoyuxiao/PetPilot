using PetPilot.Domain.Monitoring;

namespace PetPilot.UnitTests.Monitoring;

public class MonitorThresholdsTests
{
    [Theory]
    [InlineData(20, 30, MonitorAlertLevel.Normal)]
    [InlineData(72, 30, MonitorAlertLevel.Warning)]
    [InlineData(20, 80, MonitorAlertLevel.Warning)]
    [InlineData(91, 40, MonitorAlertLevel.Critical)]
    [InlineData(40, 95, MonitorAlertLevel.Critical)]
    public void Evaluate_ShouldReturnExpectedLevel(double cpu, double memory, MonitorAlertLevel expected)
    {
        var thresholds = new MonitorThresholds();

        var level = thresholds.Evaluate(cpu, memory);

        Assert.Equal(expected, level);
    }
}
