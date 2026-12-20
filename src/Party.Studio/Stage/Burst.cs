using System.Windows;
using System.Windows.Media;
using Party.Core;

namespace Party.Studio.Stage;

internal static class Burst
{
    private static readonly Geometry Sparkle = Art.Shape(
        "M0,-1 Q0,-0.08 0.84,0 Q0,0.08 0,1 Q0,0.08 -0.84,0 Q0,-0.08 0,-1 Z");
    private static readonly Geometry SpeedLine = Art.Shape("M0,0 L1,-0.06 1,0.06 Z");
    private static readonly Pen Highlight = Art.Stroke(Brushes.White, 4);
    private static readonly Pen StarEdge = Art.Stroke(Brushes.White, 0.09);
    private static readonly Pen SparkEdge = Art.Stroke(Art.Ink, 0.14);
    private static readonly Pen BubbleEdge = Art.Stroke(Brushes.White, 3);
    private static readonly Brush[] PartyColors = [Art.Amber, Art.Pink, Art.Mint, Art.Violet, Art.Sky, Brushes.White];

    // A constant sequence keeps a given timestamp identical in the preview and program.
    private static double Noise(int seed)
    {
        uint value = (uint)seed * 747796405u + 2891336453u;
        value = ((value >> (int)((value >> 28) + 4)) ^ value) * 277803737u;
        return ((value >> 22) ^ value) / 4294967296d;
    }

    public static void Shock(DrawingContext dc, Point origin, Brush tint, double seconds)
    {
        if (seconds is < 0 or > 0.72)
            return;
        double t = seconds / 0.72;
        double radius = 30 + 570 * (1 - (1 - t) * (1 - t));
        dc.PushOpacity((1 - t) * 0.88);
        dc.DrawEllipse(null, Art.Stroke(tint, 25 * (1 - t)), origin, radius, radius);
        dc.DrawEllipse(null, Highlight, origin, radius * 0.92, radius * 0.92);
        for (int i = 0; i < 17; i++)
        {
            double angle = i * Math.Tau / 17;
            var direction = new Vector(Math.Cos(angle), Math.Sin(angle));
            double length = radius * (0.78 + 0.43 * Noise(i));
            dc.DrawLine(Highlight, origin + direction * length, origin + direction * (length + 50 * (1 - t)));
        }
        dc.Pop();
    }

    public static void Impact(DrawingContext dc, Brush tint, double t, bool pair)
    {
        // Uneven manga speed lines converge from the rectangular edge without obscuring the face.
        for (int i = 0; i < 82; i++)
        {
            double angle = Math.Tau * (i + Noise(i) * 0.65) / 82;
            double x = Math.Cos(angle), y = Math.Sin(angle);
            double d = Math.Min(640 / Math.Abs(x), 360 / Math.Abs(y));
            double r = d * (0.63 + Noise(i * 53) * 0.32 + Math.Sin(8 * t + i) * 0.045);
            var p = new Point(640 + x * r, 360 + y * r);
            double thickness = i % 4 == 0 ? 260 : 30 + 62 * Noise(i * 173);
            double length = d - r + 45;
            dc.PushTransform(new MatrixTransform(length * x, length * y, -thickness * y, thickness * x, p.X, p.Y));
            Brush accent = pair && x > 0 ? Art.Sky : tint;
            var color = (i % 5) switch { 0 or 1 => accent, 2 => Art.Ink, _ => Brushes.White };
            dc.DrawGeometry(color, null, SpeedLine);
            dc.Pop();
        }
        for (int i = 0; i < 10; i++)
        {
            double side = i % 2 == 0 ? -1 : 1;
            var point = new Point(640 + side * (375 + 192 * Noise(i)), Noise(i * 68) * 560 + 100);
            Spark(dc, point, 15 + 20 * Noise(i * 34), tint, t * 135 + i * 32);
        }
    }

    public static void Fire(DrawingContext dc, Brush tint, double t, bool pair)
    {
        // Interleaving layers use different phase velocities and curl around each other.
        for (int layer = 0; layer < 3; layer++)
        {
            var fire = new StreamGeometry();
            using (var path = fire.Open())
            {
                path.BeginFigure(new(-80, 740), true, true);
                double phase = 13 * t + 1.7 * layer;
                for (int i = -1; i < 17; i++)
                {
                    double x = i * 80;
                    double sway = 36 * Math.Cos(phase + i * 2.3);
                    double power = (0.72 + 0.24 * Math.Sin(i * 4.7 + phase) + Noise(i + 7) * 0.22)
                        * (1 - 0.29 * layer);
                    double h = power * (62 + (pair ? 205 : 150) * Math.Pow(Math.Abs(x - 640) / 640, 2));
                    double baseY = 724 - 0.27 * h;
                    path.BezierTo(new(x + 45, baseY), new(x + 8 + sway, 720 - 0.65 * h),
                        new(x + 40 + sway, 720 - h), true, true);
                    path.BezierTo(new(x + 20 + sway, 720 - 0.66 * h), new(x + 79, 720 - 0.75 * h),
                        new(x + 80, baseY), true, true);
                }
                path.LineTo(new(1360, 740), true, true);
            }
            fire.Freeze();
            dc.DrawGeometry(layer switch { 0 => Art.Coral, 1 => Art.Amber, _ => Brushes.LemonChiffon }, null, fire);
        }
        for (int i = 0; i < 72; i++)
        {
            double rise = (t * 1.5 + Noise(i)) % 1;
            double x = Noise(i + 128) * 1280 + 24 * Math.Sin(6 * rise + i);
            var point = new Point(x, 755 - rise * (350 + Math.Abs(x - 640) * 0.85));
            double size = (1 - rise) * (3 + Noise(i * 876) * 9);
            dc.DrawEllipse(i % 3 == 0 ? tint : Art.Amber, null, point, size, size * 1.7);
        }
    }

    public static void Confetti(DrawingContext dc, Brush tint, double t)
    {
        for (int i = 0; i < 136; i++)
        {
            double phase = t * 1.42 - Noise(i) * 0.35;
            if (phase < 0)
                continue;
            double x = 35 + phase * (140 + Noise(i + 531) * 1410);
            if (i % 2 == 0)
                x = 1280 - x;
            double y = 705 - phase * (2240 + Noise(i + 1) * 1330) + 3200 * phase * phase;
            if (y > 730)
                continue;
            double angle = i * 4.18 + t * (8 + i % 9);
            double a = Math.Cos(angle), b = Math.Sin(angle);
            dc.PushTransform(new MatrixTransform(a, b, -b, a, x, y));
            dc.DrawRoundedRectangle(i % 4 == 0 ? tint : PartyColors[i % 6], null,
                new Rect(-7, -4, 14 + i % 13, 2 + Math.Abs(12 * Math.Sin(phase * 16 + i))), 2, 2);
            dc.Pop();
        }
    }

    public static void Stars(DrawingContext dc, Brush tint, double t)
    {
        for (int i = 0; i < 39; i++)
        {
            double phase = (t + Noise(i)) % 1;
            double x = (i % 2 == 0 ? -1 : 1) * (110 + 500 * Noise(i + 113));
            Spark(dc, new Point(640 + x + Math.Sin(i + t * 6) * 30, 740 - 800 * phase),
                5 + (24 + 40 * Noise(i + 275)) * Math.Sin(phase * Math.PI),
                i % 3 == 0 ? Art.Amber : tint, i + t * 85);
        }
    }

    internal static void Spark(DrawingContext dc, Point point, double size, Brush tint, double rotation)
    {
        double a = Math.Cos(rotation * Math.PI / 180) * size, b = Math.Sin(rotation * Math.PI / 180) * size;
        dc.PushTransform(new MatrixTransform(a, b, -b, a, point.X, point.Y));
        dc.DrawGeometry(null, SparkEdge, Sparkle);
        dc.DrawGeometry(tint, StarEdge, Sparkle);
        dc.Pop();
    }

    public static void Hearts(DrawingContext dc, Brush tint, double t)
    {
        var heart = Art.Symbol(Effect.Hearts);
        for (int i = 0; i < 32; i++)
        {
            double phase = (t * 0.94 + Noise(i * 73)) % 1;
            double x = Noise(i + 51) * 470 + 51 * Math.Sin(i + t * 7);
            if (i % 2 == 0)
                x = 1280 - x;
            double y = 790 - 885 * phase;
            double size = 28 + 70 * Noise(i) * Math.Sin(Math.PI * phase);
            if (i % 4 == 0)
                Spark(dc, new Point(x, y), size * 0.48, tint, i * 37 + 25 * t);
            else
            {
                dc.PushTransform(new RotateTransform(Math.Sin(i + t * 9) * 25, x, y));
                dc.DrawImage(heart, new Rect(x - size / 2, y - size / 2, size, size));
                dc.Pop();
            }
        }
    }

    public static void Bubbles(DrawingContext dc, Brush tint, double t)
    {
        var rim = Art.Stroke(tint, 7);
        for (int i = 0; i < 32; i++)
        {
            double phase = (t * 0.89 + Noise(i)) % 1;
            double x = 1280 * Noise(i + 312) + 42 * Math.Sin(t * 6 + i);
            var point = new Point(x, 800 - 880 * phase);
            double r = (11 + Noise(i + 512) * 56) * Math.Sin(Math.PI * phase);
            dc.DrawEllipse(null, rim, point, r, r);
            dc.DrawEllipse(null, BubbleEdge, point, r, r);
            dc.DrawEllipse(Brushes.White, null, point + new Vector(-r * 0.41, -r * 0.48), r * 0.18, r * 0.16);
        }
    }
}
