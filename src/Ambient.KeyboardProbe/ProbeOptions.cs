using System.Globalization;

namespace Ambient.KeyboardProbe;

internal readonly record struct Rgb(byte Red, byte Green, byte Blue)
{
    public static bool TryParse(string value, out Rgb color)
    {
        ReadOnlySpan<char> hex = value.AsSpan().Trim();
        if (hex.StartsWith("#", StringComparison.Ordinal))
            hex = hex[1..];

        if (hex.Length == 6 && uint.TryParse(
            hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint rgb))
        {
            color = new Rgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            return true;
        }

        color = default;
        return false;
    }

    public override string ToString() => $"#{Red:X2}{Green:X2}{Blue:X2}";
}

internal enum ProbeCommand
{
    Help,
    Check,
    Set,
    Sequence
}

internal readonly record struct ProbeOptions(ProbeCommand Command, Rgb Color = default)
{
    public static ProbeOptions Parse(string[] arguments) => arguments switch
    {
        [] or ["--help"] or ["-h"] => new(ProbeCommand.Help),
        ["--check"] => new(ProbeCommand.Check),
        ["--set", var hex] when Rgb.TryParse(hex, out Rgb color) => new(ProbeCommand.Set, color),
        ["--sequence", var hex] when Rgb.TryParse(hex, out Rgb color) => new(ProbeCommand.Sequence, color),
        _ => throw new ArgumentException("Use --check, --set RRGGBB, or --sequence RRGGBB.")
    };

    public static bool IsTargetLaptop(string? manufacturer, string? product)
    {
        if (manufacturer is null || product is null)
            return false;

        string maker = manufacturer.Trim();
        if (!maker.Equals("ASUSTeK COMPUTER INC.", StringComparison.OrdinalIgnoreCase)
            && !maker.Equals("ASUS", StringComparison.OrdinalIgnoreCase))
            return false;

        return product.Split(['_', ' ', '-'], StringSplitOptions.RemoveEmptyEntries)
            .Contains("FX506LH", StringComparer.OrdinalIgnoreCase);
    }
}
