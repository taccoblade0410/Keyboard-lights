using Ambient.KeyboardProbe;

namespace Ambient.Lighting;

internal readonly record struct Lab(double L, double A, double B)
{
    public double Chroma => Math.Sqrt(A * A + B * B);
    public double Hue => (Math.Atan2(B, A) / Math.Tau + 1) % 1;
    public double Distance(Lab other) =>
        Math.Sqrt(Math.Pow(L - other.L, 2) + Math.Pow(A - other.A, 2) + Math.Pow(B - other.B, 2));

    public static Lab Mix(Lab first, Lab second, double amount) => new(
        first.L + (second.L - first.L) * amount,
        first.A + (second.A - first.A) * amount,
        first.B + (second.B - first.B) * amount);

    private static readonly double[] Linear = Enumerable.Range(0, 256).Select(i =>
    {
        double value = i / 255.0;
        return value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
    }).ToArray();

    public static Lab FromRgb(Rgb rgb)
    {
        double r = Linear[rgb.Red], g = Linear[rgb.Green], b = Linear[rgb.Blue];
        double l = Math.Cbrt(.4122214708 * r + .5363325363 * g + .0514459929 * b);
        double m = Math.Cbrt(.2119034982 * r + .6806995451 * g + .1073969566 * b);
        double s = Math.Cbrt(.0883024619 * r + .2817188376 * g + .6299787005 * b);
        return new Lab(
            .2104542553 * l + .7936177850 * m - .0040720468 * s,
            1.9779984951 * l - 2.4285922050 * m + .4505937099 * s,
            .0259040371 * l + .7827717662 * m - .8086757660 * s);
    }

    public Lab Saturated(double amount) => new(L, A * amount, B * amount);
    public Lab Dimmed(double brightness) => new(L * brightness, A * brightness, B * brightness);

    public Rgb ToRgb()
    {
        double l = L + .3963377774 * A + .2158037573 * B;
        double m = L - .1055613458 * A - .0638541728 * B;
        double s = L - .0894841775 * A - 1.2914855480 * B;
        l *= l * l;
        m *= m * m;
        s *= s * s;
        return new Rgb(
            Encode(4.0767416621 * l - 3.3077115913 * m + .2309699292 * s),
            Encode(-1.2684380046 * l + 2.6097574011 * m - .3413193965 * s),
            Encode(-.0041960863 * l - .7034186147 * m + 1.7076147010 * s));
    }

    private static byte Encode(double linear)
    {
        linear = Math.Clamp(linear, 0, 1);
        double value = linear <= .0031308 ? linear * 12.92 : 1.055 * Math.Pow(linear, 1 / 2.4) - .055;
        return (byte)Math.Round(value * 255);
    }
}

internal static class DominantColor
{
    private const int Bins = 24;

    public static Lab? Extract(ReadOnlySpan<byte> bgra, int width, int height, int stride)
    {
        Span<double> weight = stackalloc double[Bins];
        Span<double> lightness = stackalloc double[Bins];
        Span<double> a = stackalloc double[Bins];
        Span<double> b = stackalloc double[Bins];
        weight.Clear();
        lightness.Clear();
        a.Clear();
        b.Clear();

        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int offset = y * stride + 4 * x;
            byte red = bgra[offset + 2], green = bgra[offset + 1], blue = bgra[offset];
            int maximum = Math.Max(red, Math.Max(green, blue));
            int minimum = Math.Min(red, Math.Min(green, blue));
            if (maximum < 40 || maximum - minimum < 18)
                continue;

            Lab pixel = Lab.FromRgb(new Rgb(red, green, blue));
            double chroma = pixel.Chroma;
            if (pixel.L < .27 || chroma < .035)
                continue;

            double centerDistance = Math.Abs((x + .5) / width - .5) + Math.Abs((y + .5) / height - .5);
            double contribution = Math.Min(chroma, .22) * (1.15 - .55 * centerDistance);
            int bin = (int)(pixel.Hue * Bins);
            weight[bin] += contribution;
            lightness[bin] += contribution * pixel.L;
            a[bin] += contribution * pixel.A;
            b[bin] += contribution * pixel.B;
        }

        int peak = 0;
        double peakWeight = 0;
        for (int i = 0; i < Bins; i++)
        {
            double neighborhood = weight[i] + .65 * (weight[(i + Bins - 1) % Bins] + weight[(i + 1) % Bins]);
            if (neighborhood > peakWeight)
            {
                peak = i;
                peakWeight = neighborhood;
            }
        }

        if (peakWeight < width * height * .0015)
            return null;

        int before = (peak + Bins - 1) % Bins, after = (peak + 1) % Bins;
        double total = weight[peak] + .65 * (weight[before] + weight[after]);
        return new Lab(
            (lightness[peak] + .65 * (lightness[before] + lightness[after])) / total,
            (a[peak] + .65 * (a[before] + a[after])) / total,
            (b[peak] + .65 * (b[before] + b[after])) / total);
    }
}

internal sealed class ColorSmoother(double halfLifeSeconds, double threshold)
{
    private Lab? target;
    private Lab? current;

    public void Accept(Lab next)
    {
        if (target is not Lab previous || previous.Distance(next) >= threshold)
            target = next;
    }

    public Lab? Step(double elapsedSeconds)
    {
        if (target is not Lab next)
            return current;
        double amount = 1 - Math.Pow(.5, elapsedSeconds / halfLifeSeconds);
        current = current is Lab previous ? Lab.Mix(previous, next, amount) : next;
        return current;
    }
}
