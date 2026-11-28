namespace Ambient.Lighting;

internal sealed class BassAnalyzer(int sampleRate, int channels)
{
    public const double NoiseFloor = .008;

    // Three low-pass sections form a sixth-order Butterworth filter.
    private readonly Filter[][] filters = Enumerable.Range(0, channels).Select(_ => new[]
    {
        new Filter(sampleRate, 30, .70710678, highPass: true),
        new Filter(sampleRate, 140, .51763809, highPass: false),
        new Filter(sampleRate, 140, .70710678, highPass: false),
        new Filter(sampleRate, 140, 1.93185165, highPass: false)
    }).ToArray();
    private double power;
    private double inputPower;
    private int count;

    public void Add(double sample, int channel)
    {
        inputPower += sample * sample;
        foreach (Filter filter in filters[channel])
            sample = filter.Step(sample);
        power += sample * sample;
        count++;
    }

    public double Take()
    {
        double rms = Math.Sqrt(power / Math.Max(1, count));
        // Reject brief low-frequency filter ringing from loud out-of-band attacks.
        bool hasBass = rms >= NoiseFloor && power >= inputPower * .0016;
        power = inputPower = 0;
        count = 0;
        return hasBass ? rms : 0;
    }

    private sealed class Filter
    {
        private readonly double b0, b1, b2, a1, a2;
        private double z1, z2;

        public Filter(int rate, double cutoff, double q, bool highPass)
        {
            double angle = Math.Tau * cutoff / rate;
            double cosine = Math.Cos(angle);
            double alpha = Math.Sin(angle) / (2 * q);
            double a0 = 1 + alpha;
            b0 = (1 + (highPass ? cosine : -cosine)) / (2 * a0);
            b1 = (highPass ? -2 : 2) * b0;
            b2 = b0;
            a1 = -2 * cosine / a0;
            a2 = (1 - alpha) / a0;
        }

        public double Step(double input)
        {
            double output = b0 * input + z1;
            z1 = b1 * input - a1 * output + z2;
            z2 = b2 * input - a2 * output;
            return output;
        }
    }
}

internal sealed class BassDynamics
{
    private double baseline;
    private double reference = .035;
    private double envelope;
    private double pulse;
    private double previousBass;
    private double sinceHit = 1;
    private int hit;

    public (double Level, double Pulse, int Hit) Step(double bass, double seconds, double intensity)
    {
        sinceHit += seconds;
        if (bass > Math.Max(.012, baseline * (1.72 - .28 * intensity))
            && bass > previousBass * 1.12 && sinceHit >= .22)
        {
            pulse = 1;
            sinceHit = 0;
            hit++;
        }
        previousBass = bass;
        baseline += (bass - baseline) * (1 - Math.Exp(-seconds / .65));
        if (bass > 0)
            reference += (bass - reference) * (1 - Math.Exp(-seconds / 2.5));
        double signal = Math.Clamp(bass / (Math.Max(.008, reference) * 1.35), 0, 1);
        envelope += (signal - envelope) * (1 - Math.Exp(-seconds / (signal > envelope ? .045 : .20)));
        if (sinceHit > .28)
            pulse *= Math.Exp(-seconds / .19);
        return (envelope, pulse, hit);
    }

    public static int PaletteIndex(int hit, int count) => Math.Max(0, hit - 1) % count;
}
