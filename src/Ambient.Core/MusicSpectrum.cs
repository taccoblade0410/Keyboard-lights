namespace Ambient.Lighting;

internal readonly record struct MusicBands(double Bass, double Mid, double Treble)
{
    public double Energy => Math.Max(Bass, Math.Max(Mid, Treble));
}

internal sealed class MusicSpectrum(int sampleRate, int channels)
{
    private readonly Filter[] filters = Enumerable.Range(0, channels).Select(_ => new Filter()).ToArray();
    private readonly double low = 1 - Math.Exp(-Math.Tau * 180 / sampleRate);
    private readonly double high = 1 - Math.Exp(-Math.Tau * 2400 / sampleRate);
    private double bassPower, midPower, treblePower;
    private int count;

    public void Add(double sample, int channel)
    {
        Filter filter = filters[channel];
        filter.Low += low * (sample - filter.Low);
        filter.High += high * (sample - filter.High);
        double mid = filter.High - filter.Low, treble = sample - filter.High;
        bassPower += filter.Low * filter.Low;
        midPower += mid * mid;
        treblePower += treble * treble;
        count++;
    }

    public MusicBands Take()
    {
        int length = Math.Max(1, count);
        var bands = new MusicBands(Math.Sqrt(bassPower / length), Math.Sqrt(midPower / length),
            Math.Sqrt(treblePower / length));
        bassPower = midPower = treblePower = 0;
        count = 0;
        return bands;
    }

    private sealed class Filter { public double Low, High; }
}

internal sealed class MusicDynamics
{
    private double bassBaseline;
    private double floor = .035;
    private double envelope;
    private double pulse;
    private double previousBass;
    private double sinceHit = 1;
    private int hit;

    public (double Level, double Pulse, int Band, int Hit) Step(MusicBands bands, double seconds, double intensity)
    {
        double energy = bands.Energy;
        sinceHit += seconds;
        if (bands.Bass > Math.Max(.012, bassBaseline * (1.72 - .28 * intensity))
            && bands.Bass > previousBass * 1.12 && sinceHit >= .22)
        {
            pulse = 1;
            sinceHit = 0;
            hit++;
        }
        previousBass = bands.Bass;
        bassBaseline += (bands.Bass - bassBaseline) * (1 - Math.Exp(-seconds / .65));
        if (energy > .003)
            floor += (energy - floor) * (1 - Math.Exp(-seconds / 2.5));
        double signal = energy < .0015 ? 0 : Math.Clamp(energy / (Math.Max(.008, floor) * 1.35), 0, 1);
        envelope += (signal - envelope) * (1 - Math.Exp(-seconds / (signal > envelope ? .045 : .20)));
        if (sinceHit > .28)
            pulse *= Math.Exp(-seconds / .19);

        double bass = bands.Bass * 1.15, mid = bands.Mid, high = bands.Treble * 1.3;
        int band = bass >= mid && bass >= high ? 0 : mid >= high ? 1 : 2;
        return (envelope, pulse, band, hit);
    }
}
