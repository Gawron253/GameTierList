namespace GameTierList.Core;

public readonly record struct SteamAppId
{
    public SteamAppId(long value)
    {
        if (value is <= 0 or > uint.MaxValue) throw new ArgumentOutOfRangeException(nameof(value));
        Value = (uint)value;
    }

    public uint Value { get; }
    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

public sealed record AcquisitionContext(int Year);
