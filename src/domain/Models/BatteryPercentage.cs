namespace Bzb.Domain.Models;

public readonly record struct BatteryPercentage
{
    public const int MinValue = 0;
    public const int MaxValue = 100;

    public int Value { get; }

    private BatteryPercentage(int value)
    {
        Value = value;
    }

    public static BatteryPercentage Create(int value)
    {
        if (value is < MinValue or > MaxValue)
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                value,
                $"A porcentagem de bateria deve estar entre {MinValue} e {MaxValue}.");
        }

        return new BatteryPercentage(value);
    }

    public static bool TryCreate(int value, out BatteryPercentage? result)
    {
        if (value is < MinValue or > MaxValue)
        {
            result = null;
            return false;
        }

        result = new BatteryPercentage(value);
        return true;
    }

    public BatteryLevelState Classify(int lowThresholdPercent, int criticalThresholdPercent)
    {
        if (Value == MaxValue)
        {
            return BatteryLevelState.Full;
        }

        if (Value <= criticalThresholdPercent)
        {
            return BatteryLevelState.Critical;
        }

        if (Value <= lowThresholdPercent)
        {
            return BatteryLevelState.Low;
        }

        return BatteryLevelState.Normal;
    }

    public override string ToString() => $"{Value}%";
}
