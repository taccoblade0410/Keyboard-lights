using System.Globalization;

namespace Ambient.KeyboardProbe;

public readonly record struct Rgb(byte Red, byte Green, byte Blue)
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
