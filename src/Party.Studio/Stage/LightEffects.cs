using System.Windows;
using System.Windows.Media;

namespace Party.Studio.Stage;

internal static class LightEffects
{
    private static readonly Pen Magenta = Art.Stroke(Art.Pink, 8);
    private static readonly Pen Cyan = Art.Stroke(Art.Sky, 8);
    private static readonly Pen Yellow = Art.Stroke(Art.Amber, 7);
    private static readonly Pen White = Art.Stroke(Brushes.White, 3);
    private static readonly Pen Edge = Art.Stroke(Art.Ink, 6);
    private static readonly Pen Light = Art.Stroke(Brushes.White, 8);

    // Local up is the direction from the base joint to the tip. The stage clips the beam.
    public static void Laser(DrawingContext dc, long ms, bool still, bool right)
    {
        var beam = right ? Cyan : Magenta;
        double pulse = still ? 0 : Math.Sin(ms / 127d);
        double width = 12 + 2.5 * pulse;
        dc.PushOpacity(0.28);
        dc.DrawRoundedRectangle(beam.Brush, null, new(-width * 2, -4000, width * 4, 4020), 20, 20);
        dc.Pop();
        dc.DrawRectangle(beam.Brush, null, new(-width, -4000, width * 2, 4010));
        dc.DrawLine(Light, new(0, -4000), default);

        for (int i = 0; i < 9; i++)
        {
            double t = (ms / 1850d + i / 9d) % 1;
            double radius = 55 - 30 * t;
            var point = new Point(0, -36 - t * 1450);
            dc.DrawEllipse(null, beam, point, radius, radius * 0.38);
            dc.DrawEllipse(null, White, point, radius, radius * 0.38);
        }
        dc.DrawEllipse(beam.Brush, Edge, default, 32, 32);
        dc.DrawEllipse(Brushes.White, null, default, 19, 19);
        Burst.Spark(dc, new(-32, 13), 27, Art.Amber, -13);
        Burst.Spark(dc, new(31, -20), 17, Brushes.White, 10);
    }

    public static void Fireworks(DrawingContext dc, Point tip, double scale, long ms, bool still, bool right)
    {
        var color = right ? Cyan : Magenta;
        // Keep bursts in the frame even when the user lifts a hand right up to the edge.
        double rise = Math.Clamp(117 * scale, 60, 150);
        double y = Math.Clamp(tip.Y - rise, 119, 560);
        double dy = y - tip.Y;
        double dx = Math.Clamp(tip.X + (right ? -1 : 1) * 50 * scale, 138, 1142) - tip.X;
        double phase = still ? 0.58 : ms % 1380 / 1380d;
        var target = new Point(dx, dy);
        if (phase < 0.26)
        {
            double flight = phase / 0.26;
            double ease = 1 - Math.Pow(1 - flight, 2);
            var tail = new Point(dx * flight * 0.78, dy * 0.63 * ease);
            var head = new Point(dx * flight, dy * ease);
            dc.DrawLine(color, tail, head);
            dc.DrawLine(White, tail, head);
            Burst.Spark(dc, head, 17, Brushes.White, flight * 80);
        }
        else
        {
            double t = (phase - 0.26) / 0.74;
            double spread = (1 - Math.Pow(1 - t, 3)) * Math.Min(y - 11, Math.Clamp(scale * 104, 84, 132));
            dc.PushOpacity(Math.Min(1, 3 * (1 - t)));
            for (int i = 0; i < 30; i++)
            {
                double angle = Math.Tau * i / 30 + (right ? -0.12 : 0);
                var direction = new Vector(Math.Cos(angle), Math.Sin(angle));
                double r = spread * (i % 2 == 0 ? 1.06 : 0.71);
                var head = target + r * direction + new Vector(0, 69 * t * t);
                var tail = head - direction * (r * (0.4 - 0.24 * t)) - new Vector(0, 20 * t);
                var ink = i % 3 == 0 ? Yellow : color;
                dc.DrawLine(ink, tail, head);
                dc.DrawLine(White, tail, head);
                if (i % 5 == 0)
                    Burst.Spark(dc, head, 10 + 7 * Math.Sin(t * Math.PI), ink.Brush, 35 * i + t * 120);
            }
            dc.Pop();
        }
        Burst.Spark(dc, default, 33, color.Brush, 15 + 9 * Math.Sin(ms * 0.005));
        dc.DrawEllipse(Brushes.White, null, default, 5, 5);
    }
}
