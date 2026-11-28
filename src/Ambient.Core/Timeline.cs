using Ambient.KeyboardProbe;

namespace Ambient.Lighting;

internal enum Easing { Linear, Smooth, EaseIn, EaseOut, Hold }

internal readonly record struct LightingKeyframe(double Time, Rgb Color, double Brightness, double Hold, Easing Easing)
{
    public Lab Output => Lab.FromRgb(Color).Dimmed(Brightness);
}

internal sealed class Timeline
{
    private readonly LightingKeyframe[] frames;
    private readonly bool repeat;
    public double Duration { get; }

    public Timeline(IEnumerable<LightingKeyframe> frames, bool repeat)
    {
        this.frames = frames.OrderBy(frame => frame.Time).ToArray();
        this.repeat = repeat;
        if (this.frames.Length == 0)
            throw new ArgumentException("Add at least one keyframe.");
        for (int i = 0; i < this.frames.Length; i++)
        {
            LightingKeyframe frame = this.frames[i];
            if (!double.IsFinite(frame.Time) || frame.Time is < 0 or > 86400
                || !double.IsFinite(frame.Hold) || frame.Hold is < 0 or > 86400
                || !double.IsFinite(frame.Brightness) || frame.Brightness is < 0 or > 1)
                throw new ArgumentException("Keyframes require times and holds from 0 to 86,400 seconds and brightness from 0 to 100.");
            if (i > 0 && this.frames[i - 1].Time >= frame.Time)
                throw new ArgumentException("Each keyframe needs a unique timestamp.");
        }
        Duration = this.frames[^1].Time + this.frames[^1].Hold;
    }

    public Rgb ColorAt(double elapsed)
    {
        if (repeat && Duration > 0)
            elapsed %= Duration;
        if (elapsed <= frames[0].Time)
            return frames[0].Output.ToRgb();

        int low = 0, high = frames.Length;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            if (frames[middle].Time <= elapsed)
                low = middle + 1;
            else
                high = middle;
        }

        LightingKeyframe previous = frames[low - 1];
        if (low == frames.Length || elapsed <= previous.Time + previous.Hold)
            return previous.Output.ToRgb();

        LightingKeyframe next = frames[low];
        double afterHold = previous.Time + previous.Hold;
        double t = Math.Clamp((elapsed - afterHold) / (next.Time - afterHold), 0, 1);
        double eased = previous.Easing switch
        {
            Easing.Smooth => t * t * (3 - 2 * t),
            Easing.EaseIn => t * t,
            Easing.EaseOut => 1 - (1 - t) * (1 - t),
            Easing.Hold => 0,
            _ => t
        };
        return Lab.Mix(previous.Output, next.Output, eased).ToRgb();
    }
}
