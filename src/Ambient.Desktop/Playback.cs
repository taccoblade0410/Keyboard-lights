using System.Runtime.InteropServices;

namespace Ambient.Desktop;

internal sealed record PlaybackPlan(Preset Preset, Rgb Color, Timeline? Timeline, CaptureWindow? Window, Rgb? Restore, bool ApplyOnce = false);

internal sealed class Playback(AsusKeyboard keyboard)
{
    private long lastWrite;
    public Rgb? LastColor { get; private set; }

    public string Run(PlaybackPlan plan, Action<string> status, Action<Rgb> preview, Func<bool> emergency,
        CancellationToken cancellation)
    {
        Preset options = plan.Preset;
        var report = new PlaybackReport();
        using var captureCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        using Process process = Process.GetCurrentProcess();
        TimeSpan cpuAtStart = process.TotalProcessorTime;
        Stopwatch elapsed = Stopwatch.StartNew();
        Task? captureTask = null;
        MusicCapture? music = null;
        bool wroteColor = false;
        bool completed = false;
        try
        {
            for (int seconds = options.Countdown; seconds > 0; seconds--)
            {
                status($"Starting in {seconds} s");
                Wait(TimeSpan.FromSeconds(1), cancellation);
            }

            if (plan.ApplyOnce)
            {
                Rgb output = Lab.FromRgb(plan.Color).Dimmed(options.Brightness / 100).ToRgb();
                Write(output, options.HardwareHz, preview, report, cancellation, force: true);
                return $"Keyboard acknowledged {output} · {report.WriteTiming}";
            }

            var sample = new CaptureSample();
            if (options.Mode == LightingMode.Screen)
            {
                captureTask = Task.Factory.StartNew(() => CaptureLoop(plan, sample, report, captureCancellation.Token),
                    CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
                status("Waiting for a usable screen color");
            }
            else if (options.Mode == LightingMode.Music)
                music = new MusicCapture(plan.Color, options.Intensity / 100, options.Brightness / 100, options.MultiColor);

            var smoother = new ColorSmoother(options.Smoothing, options.Threshold);
            if (plan.Timeline is Timeline firstTimeline)
            {
                wroteColor = Write(firstTimeline.ColorAt(0), options.HardwareHz, preview, report, cancellation, force: true);
                status("Sequence playing");
            }

            var clock = Stopwatch.StartNew();
            Lab? color = null;
            Lab baseColor = Lab.FromRgb(plan.Color);
            double previousTime = 0;
            long sampleSeen = 0;
            bool started = plan.Timeline != null;
            bool finished = false;
            bool? audioState = null;
            double nextAudioStatus = 0;

            while (!finished)
            {
                cancellation.ThrowIfCancellationRequested();
                if (Volatile.Read(ref sample.Error) is Exception error)
                    throw new InvalidOperationException(error.Message, error);

                double now = clock.Elapsed.TotalSeconds;
                double delta = now - previousTime;
                previousTime = now;
                CaptureValue? captured = Volatile.Read(ref sample.Value);
                if (captured != null && captured.Sequence != sampleSeen)
                {
                    sampleSeen = captured.Sequence;
                    smoother.Accept(captured.Color);
                }

                if (plan.Timeline is Timeline timeline)
                {
                    color = Lab.FromRgb(timeline.ColorAt(now));
                    finished = !options.Repeat && now >= timeline.Duration;
                }
                else if (options.Mode == LightingMode.Screen)
                {
                    color = sampleSeen == 0 ? null : smoother.Step(delta)?.Saturated(options.Saturation / 100)
                        .Dimmed(options.Brightness / 100);
                }
                else if (music != null)
                {
                    color = music.Step(delta, out bool audible);
                    if (now >= nextAudioStatus && audioState != audible)
                    {
                        audioState = audible;
                        nextAudioStatus = now + .7;
                        status(audible ? "Reacting to bass" : "Waiting for bass on the default Windows output");
                    }
                }
                else
                    color = baseColor.Dimmed(options.Brightness / 100);

                if (color is Lab output && (IsDue(options.HardwareHz) || finished))
                {
                    if (Write(output.ToRgb(), options.HardwareHz, preview, report, cancellation, force: !started))
                        wroteColor = true;

                    if (!started)
                    {
                        status(options.Mode switch
                        {
                            LightingMode.Manual when plan.Timeline is null => "Manual color active",
                            LightingMode.Screen => "Screen sync active",
                            LightingMode.Music => audioState == true ? "Reacting to bass" : "Waiting for bass on the default Windows output",
                            _ => "Sequence playing"
                        });
                        started = true;
                    }

                    if (options.Mode == LightingMode.Manual && plan.Timeline is null)
                        Wait(Timeout.InfiniteTimeSpan, cancellation);
                }

                if (!finished)
                    Wait(TimeSpan.FromMilliseconds(40), cancellation);
            }

            completed = true;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            completed = true;
        }
        finally
        {
            captureCancellation.Cancel();
            music?.Dispose();
            captureTask?.GetAwaiter().GetResult();
            if (completed && wroteColor && !emergency() && plan.Restore is Rgb restore)
                Write(restore, options.HardwareHz, preview, report, CancellationToken.None, emergency);
        }

        process.Refresh();
        report.Elapsed = elapsed.Elapsed.TotalSeconds;
        report.Cpu = (process.TotalProcessorTime - cpuAtStart).TotalSeconds;
        report.WorkingSet = process.WorkingSet64;
        return report.Summary();
    }

    private bool IsDue(int hz) =>
        lastWrite == 0 || Stopwatch.GetElapsedTime(lastWrite).TotalSeconds >= 1.0 / hz;

    private bool Write(Rgb color, int hz, Action<Rgb> preview, PlaybackReport report, CancellationToken cancellation,
        Func<bool>? emergency = null, bool force = false)
    {
        if (!force && LastColor == color)
            return false;

        while (!IsDue(hz))
        {
            double remaining = 1.0 / hz - Stopwatch.GetElapsedTime(lastWrite).TotalSeconds;
            Wait(TimeSpan.FromMilliseconds(Math.Max(1, remaining * 1000)), cancellation);
            if (emergency?.Invoke() == true)
                return false;
        }
        cancellation.ThrowIfCancellationRequested();
        if (emergency?.Invoke() == true)
            return false;

        long started = Stopwatch.GetTimestamp();
        try { keyboard.SetStaticColor(color); }
        catch (Exception cause) { throw new KeyboardOutputException(cause); }
        lastWrite = Stopwatch.GetTimestamp();
        report.RecordWrite(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        LastColor = color;
        preview(color);
        return true;
    }

    private static void CaptureLoop(PlaybackPlan plan, CaptureSample sample, PlaybackReport report, CancellationToken cancellation)
    {
        bool initialize = plan.Preset.CaptureKind == CaptureKind.Window;
        bool initialized = false;
        try
        {
            cancellation.ThrowIfCancellationRequested();
            if (initialize)
            {
                Marshal.ThrowExceptionForHR(RoInitialize(1));
                initialized = true;
            }

            using IColorCapture capture = plan.Preset.CaptureKind == CaptureKind.Window
                ? new WindowCapture(plan.Window!)
                : new RegionCapture(plan.Preset.Region!.Value);
            long sequence = 0;
            double period = 1.0 / plan.Preset.SampleHz;
            while (!cancellation.IsCancellationRequested)
            {
                long start = Stopwatch.GetTimestamp();
                Lab? next = capture.Sample();
                double seconds = Stopwatch.GetElapsedTime(start).TotalSeconds;
                report.RecordSample(seconds * 1000);
                if (next is Lab color)
                    Volatile.Write(ref sample.Value, new CaptureValue(color, ++sequence));
                if (period > seconds && cancellation.WaitHandle.WaitOne(TimeSpan.FromSeconds(period - seconds)))
                    break;
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception error)
        {
            Volatile.Write(ref sample.Error, error);
        }
        finally
        {
            if (initialized)
                RoUninitialize();
        }
    }

    private static void Wait(TimeSpan duration, CancellationToken cancellation)
    {
        if (cancellation.WaitHandle.WaitOne(duration))
            cancellation.ThrowIfCancellationRequested();
    }

    private sealed record CaptureValue(Lab Color, long Sequence);
    private sealed class CaptureSample
    {
        public CaptureValue? Value;
        public Exception? Error;
    }

    [DllImport("combase.dll")] private static extern int RoInitialize(uint type);
    [DllImport("combase.dll")] private static extern void RoUninitialize();
}

internal sealed class PlaybackReport
{
    private int writes;
    private double totalWriteMs;
    private double maxWriteMs;
    private int samples;
    private double totalSampleMs;
    public double Elapsed { get; set; }
    public double Cpu { get; set; }
    public long WorkingSet { get; set; }

    public void RecordWrite(double milliseconds)
    {
        writes++;
        totalWriteMs += milliseconds;
        maxWriteMs = Math.Max(maxWriteMs, milliseconds);
    }

    public void RecordSample(double milliseconds)
    {
        samples++;
        totalSampleMs += milliseconds;
    }

    public string WriteTiming => $"write {maxWriteMs:F2} ms";

    public string Summary() =>
        $"{Elapsed:F1}s · {writes} acknowledged writes · {samples} capture polls · {Cpu / Math.Max(.001, Elapsed) * 100:F1}% of one CPU core · {WorkingSet / 1048576d:F0} MiB\n" +
        $"Write mean {totalWriteMs / Math.Max(1, writes):F2} ms · max {maxWriteMs:F2} ms · capture poll mean {totalSampleMs / Math.Max(1, samples):F2} ms";
}

internal sealed class KeyboardOutputException(Exception cause) : IOException(cause.Message, cause);
