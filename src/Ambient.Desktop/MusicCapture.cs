using System.Buffers.Binary;
using NAudio.Wave;

namespace Ambient.Desktop;

internal sealed class MusicCapture : IDisposable
{
    private readonly WasapiLoopbackCapture capture;
    private readonly MusicSpectrum spectrum;
    private readonly MusicDynamics dynamics = new();
    private readonly int channels;
    private readonly int analyzedChannels;
    private readonly int bytes;
    private readonly bool floating;
    private readonly double intensity;
    private readonly double brightness;
    private readonly Lab[] palette;
    private AudioFrame? latest;
    private Exception? failure;

    public MusicCapture(Rgb color, double intensity, double brightness)
    {
        this.intensity = intensity;
        this.brightness = brightness;
        double hue = UiColor.ToHsv(color).Hue;
        palette = [Lab.FromRgb(color), CreateColor(109), CreateColor(224), CreateColor(55)];
        Lab CreateColor(double offset) => Lab.FromRgb(UiColor.FromHsv((hue + offset) % 360, .91, 1));

        capture = new WasapiLoopbackCapture();
        try
        {
            WaveFormat format = capture.WaveFormat;
            if (format is WaveFormatExtensible extended)
                format = extended.ToStandardWaveFormat();

            channels = format.Channels;
            analyzedChannels = Math.Min(2, channels);
            bytes = format.BitsPerSample / 8;
            floating = format.Encoding == WaveFormatEncoding.IeeeFloat && bytes == 4;
            if (!floating && !(format.Encoding == WaveFormatEncoding.Pcm && bytes is >= 2 and <= 4))
                throw new InvalidOperationException($"Unsupported Windows playback format ({format}).");
            spectrum = new MusicSpectrum(format.SampleRate, analyzedChannels);
            capture.DataAvailable += DataAvailable;
            capture.RecordingStopped += RecordingStopped;
            capture.StartRecording();
        }
        catch
        {
            capture.Dispose();
            throw;
        }
    }

    private void DataAvailable(object? sender, WaveInEventArgs args)
    {
        ReadOnlySpan<byte> buffer = args.Buffer.AsSpan(0, args.BytesRecorded);
        int block = channels * bytes;
        for (int offset = 0; offset + block <= buffer.Length; offset += block)
        for (int channel = 0; channel < analyzedChannels; channel++)
        {
            ReadOnlySpan<byte> raw = buffer.Slice(offset + channel * bytes, bytes);
            double sample = floating ? BinaryPrimitives.ReadSingleLittleEndian(raw) : bytes switch
            {
                2 => BinaryPrimitives.ReadInt16LittleEndian(raw) / 32768d,
                3 => ((raw[0] << 8) | (raw[1] << 16) | (raw[2] << 24)) / 2147483648d,
                _ => BinaryPrimitives.ReadInt32LittleEndian(raw) / 2147483648d
            };
            spectrum.Add(double.IsFinite(sample) ? Math.Clamp(sample, -1, 1) : 0, channel);
        }

        Volatile.Write(ref latest, new AudioFrame(spectrum.Take(), Stopwatch.GetTimestamp()));
    }

    private void RecordingStopped(object? sender, StoppedEventArgs args) =>
        Volatile.Write(ref failure, args.Exception ?? new IOException("System audio capture ended."));

    public Lab Step(double elapsed, out bool audible)
    {
        if (Volatile.Read(ref failure) is Exception error)
            throw new IOException("Could not continue using the default Windows audio output.", error);

        AudioFrame? frame = Volatile.Read(ref latest);
        MusicBands bands = frame != null && Stopwatch.GetElapsedTime(frame.Stamp).TotalSeconds < .28
            ? frame.Bands : default;
        audible = bands.Energy >= .0015;
        var (level, pulse, band, hit) = dynamics.Step(bands, elapsed, intensity);
        Lab color = Lab.Mix(palette[0], palette[band], .50 + .50 * intensity);
        if (pulse > .01)
            color = Lab.Mix(color, palette[(hit - 1) % palette.Length], pulse * (.45 + .55 * intensity));
        double levelRange = (.36 - .26 * intensity) + (.52 + .34 * intensity) * level;
        double punch = pulse * (.12 + .40 * intensity);
        return color.Dimmed(brightness * Math.Min(1, levelRange + punch));
    }

    public void Dispose()
    {
        capture.DataAvailable -= DataAvailable;
        capture.RecordingStopped -= RecordingStopped;
        capture.Dispose();
    }

    private sealed record AudioFrame(MusicBands Bands, long Stamp);
}
