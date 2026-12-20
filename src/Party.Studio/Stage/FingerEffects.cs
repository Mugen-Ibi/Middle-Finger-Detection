using System.Windows;
using System.Windows.Media;
using Party.Core;

namespace Party.Studio.Stage;

/// <summary>Continuous fingertip treatments. All dimensions scale with the projected finger length.</summary>
internal static class FingerEffects
{
    private static readonly Geometry Flame = Art.Shape(
        "M0,30 C-35,30 -62,4 -44,-43 Q-40,-22 -25,-23 C-5,-51 -34,-70 2,-115 " +
        "C-5,-83 41,-73 29,-36 Q45,-47 41,-64 C68,-2 40,30 0,30 Z");
    private static readonly Geometry Star = Art.Shape(
        "M0,-56 L16,-19 56,-16 26,11 35,51 0,30 -35,51 -26,11 -56,-16 -16,-19 Z");
    private static readonly Geometry Caution = Art.Shape("M-18,0 L-4,-8 18,-8 4,0 Z");
    private static readonly Geometry Cross = Art.Shape("M-13,-13 L13,13 M13,-13 L-13,13");
    private static readonly Pen Outline = Art.Stroke(Art.Ink, 11);
    private static readonly Pen Rim = Art.Stroke(Brushes.White, 18);
    private static readonly Pen CrossStroke = Art.Stroke(Brushes.White, 8);
    private static readonly Pen Blue = Art.Stroke(Art.Sky, 10);
    private static readonly Pen Purple = Art.Stroke(Art.Violet, 17);
    private static readonly Pen Core = Art.Stroke(Brushes.White, 4);
    private static readonly Pen Hot = Art.Stroke(Art.Coral, 5);
    private static readonly Pen ArcGlow = Art.Stroke(Art.Brush(0x6434CF), 23);

    public static void Draw(DrawingContext dc, Fingers fingers, FingerStyle style, long ms, bool still)
    {
        if (fingers.Left is not Finger a)
            return;
        var b = fingers.Right;
        if (style == FingerStyle.Lightning && b.HasValue)
            Bridge(dc, a.Tip, b.Value.Tip, ms);
        if (style == FingerStyle.Fire && b.HasValue && !still)
            Embers(dc, a.Tip, b.Value.Tip, ms);
        DrawOne(dc, a, style, ms, still, false);
        if (b.HasValue)
            DrawOne(dc, b.Value, style, ms + (still ? 0 : 347), still, true);
    }

    private static void DrawOne(DrawingContext dc, Finger finger, FingerStyle style, long time, bool still, bool right)
    {
        var direction = finger.Tip - finger.Base;
        double rot = Math.Atan2(direction.X, -direction.Y) * 180 / Math.PI;
        double scale = Math.Clamp(finger.Length / 145, 0.4, 1.55);
        double pulse = still ? 1 : 1 + 0.055 * Math.Sin(time * 0.009);
        dc.PushTransform(new TranslateTransform(finger.Tip.X, finger.Tip.Y));
        if (style == FingerStyle.Fireworks)
        {
            LightEffects.Fireworks(dc, finger.Tip, scale, time, still, right);
            dc.Pop();
            return;
        }
        if (style == FingerStyle.Tape)
        {
            dc.PushTransform(new RotateTransform(rot));
            Tape(dc, Math.Clamp(direction.Length, 22, 680));
            dc.Pop();
            dc.Pop();
            return;
        }

        // Keep a recognizable flame when a close-up puts the tip at the top edge.
        // Shorten it first, then seat its base a little lower along the same finger.
        bool positionFlame = style == FingerStyle.Fire && direction.LengthSquared > 0;
        if (positionFlame)
        {
            const int flameHeight = 136;
            direction.Normalize();
            double horizontal = Room(finger.Tip.X, direction.X, 1280);
            double vertical = Room(finger.Tip.Y, direction.Y, 720);
            double available = Math.Min(horizontal, vertical);
            double inset = Math.Clamp(flameHeight * scale * pulse - available, 0, finger.Length * 0.23);
            scale = Math.Clamp((available + inset) / (flameHeight * pulse), 0.37, scale);
            dc.PushTransform(new TranslateTransform(-direction.X * inset, -direction.Y * inset));
        }
        dc.PushTransform(new ScaleTransform(scale * pulse, scale * pulse));
        switch (style)
        {
            case FingerStyle.Laser:
                dc.PushTransform(new RotateTransform(rot));
                LightEffects.Laser(dc, time, still, right);
                dc.Pop();
                break;
            case FingerStyle.Fire:
                dc.PushTransform(new RotateTransform(rot));
                Fire(dc, time, still);
                dc.Pop();
                break;
            case FingerStyle.Lightning:
                Corona(dc, time, still);
                break;
            case FingerStyle.Star:
                dc.PushTransform(new RotateTransform(still ? -10 : time * 0.055 % 360));
                dc.DrawGeometry(null, Rim, Star);
                dc.DrawGeometry(Art.Amber, Outline, Star);
                dc.Pop();
                dc.DrawEllipse(Art.Ink, null, new(-9, 0), 4, 7);
                dc.DrawEllipse(Art.Ink, null, new(9, 0), 4, 7);
                break;
            case FingerStyle.Heart:
                dc.DrawImage(Art.Symbol(Effect.Hearts), new Rect(-61, -61, 122, 122));
                break;
        }
        dc.Pop();
        dc.Pop();
        if (positionFlame)
            dc.Pop();
    }

    private static double Room(double coordinate, double direction, double size) =>
        Math.Abs(direction) < 0.001 ? double.PositiveInfinity : (direction < 0 ? -coordinate : size - coordinate) / direction;

    private static void Fire(DrawingContext dc, long time, bool still)
    {
        double phase = time * 0.008;
        if (!still)
        {
            for (int i = 0; i < 12; i++)
            {
                double t = (time / 770d + 0.618 * i) % 1;
                double x = Math.Sin(i * 23 + t * 4) * (35 + 40 * t);
                double y = -15 - 140 * t;
                double size = (1 - t) * (3 + i % 6);
                dc.DrawEllipse(i % 2 == 0 ? Art.Amber : Art.Coral, null, new(x, y), size, size * 1.55);
            }
        }
        dc.PushTransform(new SkewTransform(5 * Math.Sin(phase * 2.1), 0));
        dc.DrawGeometry(null, Rim, Flame);
        dc.DrawGeometry(Art.Coral, Outline, Flame);
        dc.PushTransform(new ScaleTransform(-0.72, 0.70 + 0.08 * Math.Sin(phase * 2.7), 0, 17));
        dc.DrawGeometry(Art.Amber, Hot, Flame);
        dc.PushTransform(new ScaleTransform(-0.58, 0.6 + 0.075 * Math.Cos(phase * 1.5), 0, 12));
        dc.DrawGeometry(Brushes.White, null, Flame);
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }

    private static void Corona(DrawingContext dc, long time, bool still)
    {
        dc.PushTransform(new RotateTransform(still ? 0 : time * 0.065 % 360));
        for (int i = 0; i < 7; i++)
        {
            double phase = i * 2.399 + time * 0.004;
            int distance = (int)(58 + 17 * Math.Sin(phase));
            var kink = new Point(i % 2 == 0 ? 14 : -8, -33);
            dc.DrawLine(Purple, default, kink);
            dc.DrawLine(Blue, kink, new Point(0, -distance));
            dc.DrawLine(Core, default, kink);
            dc.DrawLine(Core, kink, new Point(0, -distance));
            dc.PushTransform(new RotateTransform(360d / 7));
        }
        for (int i = 0; i < 8; i++)
            dc.Pop();
        dc.DrawEllipse(Brushes.White, Blue, default, 18, 18);
    }

    private static void Bridge(DrawingContext dc, Point from, Point to, long ms)
    {
        double rise = Math.Clamp((to - from).Length * 0.23, 60, 180);
        rise = Math.Clamp(Math.Min(from.Y, to.Y) - 42, 0, rise);
        var arc = new StreamGeometry();
        using (var path = arc.Open())
        {
            path.BeginFigure(from, false, false);
            for (int i = 1; i < 34; i++)
            {
                double t = i / 34d;
                double shake = Math.Sin(i * 17.5 + ms * 0.008) * 10 + Math.Sin(i * 6.71 + ms * 0.017) * 8;
                var point = from + (to - from) * t;
                point.Y += (shake - rise) * Math.Sin(t * Math.PI);
                path.LineTo(point, true, true);
            }
            path.LineTo(to, true, true);
        }
        arc.Freeze();
        dc.DrawGeometry(null, ArcGlow, arc);
        dc.DrawGeometry(null, Blue, arc);
        dc.DrawGeometry(null, Core, arc);
        if (ms != 0)
        {
            for (int i = 0; i < 3; i++)
            {
                double t = (ms / 1150d + i / 3d) % 1;
                var point = from + (to - from) * t;
                point.Y -= rise * Math.Sin(t * Math.PI);
                dc.DrawEllipse(Brushes.White, Blue, point, 9, 9);
            }
        }
    }

    private static void Embers(DrawingContext dc, Point a, Point b, long time)
    {
        for (int i = 0; i < 20; i++)
        {
            double t = (time / 950d + i * 0.05) % 1;
            var p = (i % 2 == 0 ? a : b) + (b - a) * (i % 2 == 0 ? 1 : -1) * t;
            p.Y -= Math.Sin(Math.PI * t) * 105 + Math.Sin(17 * i + 6 * t) * 18;
            dc.DrawEllipse(Art.Amber, Hot, p, 4 + i % 5, 4 + i % 5);
        }
    }

    private static void Tape(DrawingContext dc, double length)
    {
        double w = Math.Clamp(length * 0.3, 15, 78);
        dc.DrawRoundedRectangle(Art.Ink, null, new Rect(-w, -w * 0.6, w * 2, length + w), 5, 5);
        dc.PushTransform(new ScaleTransform(w / 44, w / 44));
        for (int i = -1; i <= 1; i++)
        {
            dc.PushTransform(new TranslateTransform(i * 24, -10));
            dc.DrawGeometry(Art.Amber, null, Caution);
            dc.Pop();
            dc.PushTransform(new TranslateTransform(i * 24, length * 44 / w + 10));
            dc.DrawGeometry(Art.Amber, null, Caution);
            dc.Pop();
        }
        dc.PushTransform(new TranslateTransform(0, length * 22 / w));
        dc.DrawGeometry(null, CrossStroke, Cross);
        dc.Pop();
        dc.Pop();
    }
}
