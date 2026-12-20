using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Party.Core;

namespace Party.Studio.Stage;

/// <summary>One finite burst. Time is sampled, so the two windows never drift out of sync.</summary>
internal sealed class Cue
{
    private static readonly Typeface DisplayFace = new(new FontFamily(new Uri(Art.PackRoot),
        "./Fonts/lilitaone/#Lilita One, ./Fonts/mplusrounded1c/#Rounded Mplus 1c Black, Yu Gothic UI, Segoe UI Emoji"),
        FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private readonly long start;
    private readonly DrawingGroup? caption;
    private readonly Point origin;
    private readonly Point? partner;
    private readonly Brush tint;

    public Cue(Gesture pose, Reaction settings, long now, Fingers fingers = default, bool stamp = false)
    {
        Pose = pose;
        Settings = settings;
        HasStamp = stamp;
        start = now;
        tint = Art.Color(settings.Tint);
        bool pair = pose == Gesture.DoubleMiddle;
        origin = fingers.Left?.Tip ?? (pair ? new(425, 190) : new Point(640, 210));
        if (pair)
            partner = fingers.Right?.Tip ?? new Point(855, 190);
        caption = Caption(settings.Caption.Trim(), tint);
    }

    public Gesture Pose { get; }
    public Reaction Settings { get; }
    public bool HasStamp { get; }
    public bool Finished(long now) => now - start >= Settings.DurationMs;

    // For manual output without a camera, and for exported stickers, give the
    // fingertips an actual anchor. Never use a camera bitmap as a substitute.
    public void DrawStamp(DrawingContext dc, long now, bool still)
    {
        if (!HasStamp || Finished(now))
            return;
        double ms = still ? 0 : Math.Max(0, now - start);
        double enter = still ? 1 : Math.Min(1, ms / 340);
        double exit = still ? 1 : Math.Clamp((Settings.DurationMs - ms) / 215, 0, 1);
        double lift = 360 * Math.Pow(1 - enter, 3) - 28 * Math.Sin(enter * Math.PI) + 100 * (1 - exit);
        double size = 365 + 18 * Math.Sin(enter * Math.PI);
        double swing = Math.Sin(ms * 0.007) * 6;
        bool pair = Pose == Gesture.DoubleMiddle;
        dc.PushOpacity(Math.Min(enter * 3, exit));
        var a = DrawHand(dc, pair ? 432 : 640, 333 + lift, size, -6 + swing, false);
        Finger? b = pair ? DrawHand(dc, 848, 333 + lift, size, 6 - swing, true) : null;
        if (Pose is Gesture.Middle or Gesture.DoubleMiddle && Settings.Finger != FingerStyle.None)
            FingerEffects.Draw(dc, new(a, b), Settings.Finger, (long)ms, still);
        dc.Pop();
    }

    private Finger DrawHand(DrawingContext dc, double x, double y, double size, double angle, bool flip)
    {
        var matrix = Matrix.Identity;
        matrix.Translate(-128, -128);
        matrix.Scale((flip ? -size : size) / 256, size / 256);
        matrix.Rotate(angle);
        matrix.Translate(x, y);
        dc.PushTransform(new MatrixTransform(matrix));
        dc.DrawImage(Art.Hand(Pose), new Rect(0, 0, 256, 256));
        dc.Pop();
        return new(matrix.Transform(new Point(120, 108)), matrix.Transform(new Point(120, 18)));
    }

    public void DrawBackground(DrawingContext dc, long now, bool still)
    {
        if (Finished(now))
            return;
        double t = still ? 0.33 : Math.Max(0, (now - start) / (double)Settings.DurationMs);
        double strength = still ? 1 : Math.Min(1, (1 - t) * 5);
        dc.PushOpacity(strength);

        if (!still && (Pose is Gesture.Middle or Gesture.DoubleMiddle))
        {
            double seconds = Math.Max(0, (now - start) / 1000d);
            Burst.Shock(dc, origin, tint, seconds);
            if (partner.HasValue)
            {
                Burst.Shock(dc, partner.Value, Art.Sky, seconds);
                Burst.Shock(dc, new(640, 440), tint, seconds - 0.28);
            }
        }

        switch (Settings.Effect)
        {
            case Effect.Impact:
                Burst.Impact(dc, tint, t, partner.HasValue);
                break;
            case Effect.Fire:
                Burst.Fire(dc, tint, t, partner.HasValue);
                break;
            case Effect.Confetti:
                Burst.Confetti(dc, tint, t);
                break;
            case Effect.Stars:
                Burst.Stars(dc, tint, t);
                break;
            case Effect.Hearts:
                Burst.Hearts(dc, tint, t);
                break;
            case Effect.Bubbles:
                Burst.Bubbles(dc, tint, t);
                break;
        }
        dc.Pop();
    }

    public void DrawCaption(DrawingContext dc, long now, bool still)
    {
        if (caption is null || Finished(now))
            return;
        double ms = Math.Clamp(now - start, 0, Settings.DurationMs);
        double into = still ? 1 : Math.Min(1, ms / 300);
        double exit = still ? 1 : Math.Min(1, (Settings.DurationMs - ms) / 260);
        // Back easing: a quick overshoot followed by a single settling motion.
        double k = into - 1;
        double scale = Math.Max(0, (1 + 3.4 * k * k * k + 2.4 * k * k) * (0.7 + 0.3 * exit));
        if (scale < 0.001)
            return;
        double bounce = still ? 0 : Math.Sin(ms / 204) * 5;
        dc.PushOpacity(exit);
        dc.PushTransform(new TranslateTransform(640, 555 + bounce + 90 * (1 - exit)));
        dc.PushTransform(new RotateTransform(-4 + (1 - into) * 13));
        dc.PushTransform(new ScaleTransform(scale, scale));
        dc.DrawDrawing(caption);
        dc.Pop();
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }

    private static DrawingGroup? Caption(string text, Brush fill)
    {
        if (text.Length == 0)
            return null;
        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            DisplayFace, 140, Brushes.White, 1);
        var letters = formatted.BuildGeometry(default);
        var bounds = letters.Bounds;
        if (bounds.IsEmpty || bounds.Width < 1 || bounds.Height < 1)
            return null;

        var matrix = Matrix.Identity;
        matrix.Translate(-bounds.X - bounds.Width / 2, -bounds.Y - bounds.Height / 2);
        matrix.Skew(-9, 0);
        double fit = Math.Min(2.2, Math.Min(140 / bounds.Height, 950 / bounds.Width));
        matrix.Scale(fit, fit);
        letters.Transform = new MatrixTransform(matrix);
        double weight = Math.Clamp(fit * 14, 3, 17);
        var result = new DrawingGroup();
        using (var dc = result.Open())
        {
            dc.PushTransform(new TranslateTransform(0, weight * 0.65));
            dc.DrawGeometry(Art.Ink, Art.Stroke(Art.Ink, weight * 2.7), letters);
            dc.Pop();
            dc.DrawGeometry(Brushes.White, Art.Stroke(Brushes.White, weight * 2.5), letters);
            dc.DrawGeometry(Art.Ink, Art.Stroke(Art.Ink, weight * 1.6), letters);
            dc.DrawGeometry(fill, null, letters);
        }
        result.Freeze();
        return result;
    }
}
