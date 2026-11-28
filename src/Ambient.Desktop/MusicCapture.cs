using System.Buffers.Binary;
using NAudio.Wave;

namespace Ambient.Desktop;

internal sealed class MusicCapture : IDisposable
{
    private readonly WasapiLoopbackCapture capture;
    private long lastSample;
    private double energy;
    private Exception? failure;
    private double envelope;
    private double baseline;

    public MusicCapture()
    {
        capture = new WasapiLoopbackCapture();
        try
        {
            if (capture.WaveFormat.Encoding != WaveFormatEncoding.IeeeFloat || capture.WaveFormat.BitsPerSample != 32)
                capture.WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(
                    capture.WaveFormat.SampleRate, capture.WaveFormat.Channels);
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
        double square = 0;
        int samples = args.BytesRecorded / 4;
        for (int i = 0; i < samples; i += 4)
        {
            float value = BinaryPrimitives.ReadSingleLittleEndian(args.Buffer.AsSpan(i * 4, 4));
            if (float.IsFinite(value))
                square += value * value;
        }
        Volatile.Write(ref energy, Math.Sqrt(square / Math.Max(1, (samples + 3) / 4)));
        Volatile.Write(ref lastSample, Stopwatch.GetTimestamp());
    }

    private void RecordingStopped(object? sender, StoppedEventArgs args) =>
        Volatile.Write(ref failure, args.Exception ?? new IOException("System audio capture ended."));

    public (double Energy, double Change) Step(double elapsed)
    {
        if (Volatile.Read(ref failure) is Exception error)
            throw new IOException("Could not continue using the default Windows audio output.", error);

        long stamp = Volatile.Read(ref lastSample);
        double rms = stamp == 0 || Stopwatch.GetElapsedTime(stamp).TotalSeconds > .35
            ? 0 : Volatile.Read(ref energy);
        double normal = Math.Clamp((20 * Math.Log10(Math.Max(rms, .0001)) + 54) / 48, 0, 1);
        envelope += (normal - envelope) * (1 - Math.Exp(-elapsed / (normal > envelope ? .8 : 2.0)));
        baseline += (envelope - baseline) * (1 - Math.Exp(-elapsed / 7));
        return (envelope, Math.Clamp((envelope - baseline) * 2, -.7, .7));
    }

    public void Dispose()
    {
        capture.DataAvailable -= DataAvailable;
        capture.RecordingStopped -= RecordingStopped;
        capture.Dispose();
    }
}
