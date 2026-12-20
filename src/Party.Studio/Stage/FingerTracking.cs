using System.Numerics;
using System.Windows;
using Party.Core;
using Party.Studio.Capture;

namespace Party.Studio.Stage;

internal readonly record struct Viewport(int Width, int Height, bool Mirror)
{
    public Rect Bounds
    {
        get
        {
            double scale = Math.Min(1280d / Width, 720d / Height);
            double w = Width * scale, h = Height * scale;
            return new((1280 - w) / 2, (720 - h) / 2, w, h);
        }
    }

    public Point Map(Vector2 p)
    {
        var bounds = Bounds;
        return new(bounds.X + (Mirror ? Width - p.X : p.X) * bounds.Width / Width,
            bounds.Y + p.Y * bounds.Height / Height);
    }
}

internal readonly record struct Finger(Point Base, Point Tip)
{
    public double Length => Math.Clamp((Tip - Base).Length, 22, 240);

    public static Finger From(Hand hand, Viewport viewport)
    {
        var p = hand.Points;
        return new(viewport.Map(p[9]), viewport.Map(p[12]));
    }

    public Finger Follow(Finger last, long elapsedMs)
    {
        var delta = (Tip - last.Tip).Length;
        if (delta > Length || elapsedMs > 120)
            return this;
        // Suppress stationary jitter, but give deliberate flicks a fast response.
        double blend = Math.Clamp(1 - Math.Exp(-elapsedMs / 43d) + delta / Length, 0.25, 1);
        return new(last.Base + (Base - last.Base) * blend, last.Tip + (Tip - last.Tip) * blend);
    }
}

internal readonly record struct Fingers(Finger? Left, Finger? Right = null)
{
    public Gesture Pose => Left is null ? Gesture.None : Right is null ? Gesture.Middle : Gesture.DoubleMiddle;

    // Starting positions for editing a transparent overlay or a photo without a matching pose.
    public static Fingers Centered(Gesture pose, Photo? photo)
    {
        var bounds = photo is null ? new Rect(0, 0, 1280, 720)
            : new Viewport(photo.Image.PixelWidth, photo.Image.PixelHeight, false).Bounds;
        Finger At(double fraction)
        {
            double x = bounds.X + bounds.Width * fraction;
            double y = bounds.Y + bounds.Height * 0.34;
            return new Finger(new(x, y + Math.Clamp(bounds.Height * 0.22, 65, 160)), new(x, y));
        }
        return pose == Gesture.DoubleMiddle ? new(At(0.31), At(0.69)) : new(At(0.5));
    }

    public static Fingers Sample(Gesture pose) => pose switch
    {
        Gesture.Middle => new(new Finger(new(172, 360), new(187, 198))),
        Gesture.DoubleMiddle => new(new Finger(new(177, 360), new(201, 186)),
            new Finger(new(1103, 360), new(1078, 186))),
        _ => default,
    };
}

internal sealed class FingerTracking
{
    private long lastSeen;
    private long lastPair;
    public Fingers Visible { get; private set; }

    public void Clear()
    {
        Visible = default;
        lastSeen = lastPair = 0;
    }

    public void Update(HandFrame frame, Viewport viewport, long now)
    {
        if (frame.First is { Gesture: not Gesture.None } && frame.Second is { Gesture: not Gesture.None }
            && frame.Pose == Gesture.None)
        {
            Clear();
            return;
        }
        Finger? a = frame.First is { Gesture: Gesture.Middle } first ? Finger.From(first, viewport) : null;
        Finger? b = frame.Second is { Gesture: Gesture.Middle } second ? Finger.From(second, viewport) : null;
        if (a is null || a.Value.Tip.X > b?.Tip.X)
            (a, b) = (b, a);
        if (a is null)
        {
            if (now - lastSeen > 110)
                Clear();
            return;
        }

        // A brief loss of one detection must not swap the two sides of the electric arc.
        if (b is null && Visible.Left is Finger priorLeft && Visible.Right is Finger priorRight &&
            now - lastPair <= 110)
        {
            if ((priorLeft.Tip - a.Value.Tip).Length < (priorRight.Tip - a.Value.Tip).Length)
                b = priorRight;
            else
                (a, b) = (priorLeft, a);
        }
        else if (b.HasValue)
        {
            lastPair = now;
        }

        if (Visible.Left is Finger left)
            a = a.Value.Follow(left, now - lastSeen);
        if (Visible.Right is Finger right && b.HasValue)
            b = b.Value.Follow(right, now - lastSeen);
        Visible = new(a, b);
        lastSeen = now;
    }
}
