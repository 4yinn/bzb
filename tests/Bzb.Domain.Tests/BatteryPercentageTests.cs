using Bzb.Domain.Models;
using Xunit;

namespace Bzb.Domain.Tests;

public sealed class BatteryPercentageTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(50)]
    [InlineData(100)]
    public void Create_WithValidValue_ReturnsBatteryPercentage(int value)
    {
        BatteryPercentage percentage = BatteryPercentage.Create(value);

        Assert.Equal(value, percentage.Value);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(-100)]
    [InlineData(101)]
    [InlineData(255)]
    public void Create_WithOutOfRangeValue_ThrowsArgumentOutOfRangeException(int value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BatteryPercentage.Create(value));
    }

    [Theory]
    [InlineData(-1, false, null)]
    [InlineData(0, true, 0)]
    [InlineData(75, true, 75)]
    [InlineData(100, true, 100)]
    [InlineData(101, false, null)]
    public void TryCreate_ReturnsExpectedResultWithoutFallback(int raw, bool expectedSuccess, int? expectedValue)
    {
        bool created = BatteryPercentage.TryCreate(raw, out BatteryPercentage? result);

        Assert.Equal(expectedSuccess, created);
        Assert.Equal(expectedValue, result?.Value);
    }

    [Theory]
    [InlineData(5, 20, 10, BatteryLevelState.Critical)]
    [InlineData(10, 20, 10, BatteryLevelState.Critical)]
    [InlineData(15, 20, 10, BatteryLevelState.Low)]
    [InlineData(20, 20, 10, BatteryLevelState.Low)]
    [InlineData(50, 20, 10, BatteryLevelState.Normal)]
    [InlineData(99, 20, 10, BatteryLevelState.Normal)]
    [InlineData(100, 20, 10, BatteryLevelState.Full)]
    public void Classify_UsesConfiguredThresholds(
        int value,
        int lowThreshold,
        int criticalThreshold,
        BatteryLevelState expected)
    {
        BatteryPercentage percentage = BatteryPercentage.Create(value);

        BatteryLevelState state = percentage.Classify(lowThreshold, criticalThreshold);

        Assert.Equal(expected, state);
    }
}
