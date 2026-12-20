using System.Windows;
using System.Windows.Media;
using Party.Core;

namespace Party.Studio.Stage;

/// <summary>A short history of visible fingertips, never of image buffers.</summary>
internal sealed class FingerTrail
{
    private const int LifetimeMs = 235;
    // At most 8 samples within a trail at the camera's 29 ms minimum interval.
    private readonly (long Time, Fingers Pair)[] samples = new (long, Fingers)[10];
    private int count;
    private FingerStyle active;

    public void Clear()
    {
        Array.Clear(samples);
        count = 0;
    }

    public void Record(Fingers pair, FingerStyle style, long now)
    {
        if (pair.Left is null || style is FingerStyle.None or FingerStyle.Tape)
        {
            Clear();
            return;
        }
        if (count > 0 && (style != active || pair.Pose != samples[0].Pair.Pose || now - samples[0].Time is <= 0 or > 165))
            Clear();

        active = style;
        count = Math.Min(samples.Length, count + 1);
        Array.Copy(samples, 0, samples, 1, count - 1);
        samples[0] = (now, pair);
    }

    public void Draw(DrawingContext dc, FingerStyle style, long now)
    {
        if (count < 2 || active != style)
            return;
        for (int i = count - 1; i > 0; --i)
        {
            var (time, pair) = samples[i];
            var (next, target) = samples[i - 1];
            if (now - next >= LifetimeMs)
                continue;
            if (pair.Left is Finger a && target.Left is Finger b)
                Scatter(dc, a, b, now - time, next - time, false);
            if (pair.Right is Finger c && target.Right is Finger d)
                Scatter(dc, c, d, now - time, next - time, true);
        }
    }

    private void Scatter(DrawingContext dc, Finger from, Finger to, long age, long duration, bool right)
    {
        var movement = to.Tip - from.Tip;
        double distance = movement.Length;
        // Ignore jitter at rest and jumps between unrelated detections.
        if (distance < Math.Max(5, duration * 0.13) || distance > Math.Clamp(from.Length * 1.6, 90, 235))
            return;
        double scale = Math.Clamp(from.Length / 135, 0.65, 1.35);
        var brush = active switch
        {
            FingerStyle.Fire => Art.Coral,
            FingerStyle.Lightning => right ? Art.Violet : Art.Sky,
            FingerStyle.Star => Art.Amber,
            FingerStyle.Heart => Art.Pink,
            _ => right ? Art.Sky : Art.Pink,
        };
        int dots = Math.Clamp((int)(distance / (8 * scale)), 1, 16);
        for (int i = 0; i < dots; i++)
        {
            double t = (double)i / dots;
            double fade = 1 - (age - duration * t) / LifetimeMs;
            if (fade is <= 0 or > 1)
                continue;
            var point = from.Tip + movement * t;
            point.Y -= 22 * (1 - fade) * (1 - fade);
            double size = (3 + 7 * fade) * scale;
            dc.PushOpacity(fade * 0.86);
            if (i == 0 && active is FingerStyle.Star or FingerStyle.Fireworks)
                Burst.Spark(dc, point, 1.6 * size, brush, fade * 80);
            else if (i == 0 && active == FingerStyle.Heart)
                dc.DrawImage(Art.Symbol(Effect.Hearts), new Rect(point.X - size, point.Y - size, 2 * size, 2 * size));
            else
            {
                dc.DrawEllipse(brush, null, point, size, size);
                dc.DrawEllipse(active == FingerStyle.Fire ? Art.Amber : Brushes.White, null, point, 0.46 * size, 0.46 * size);
            }
            dc.Pop();
        }
    }
}
