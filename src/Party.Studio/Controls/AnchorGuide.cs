using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Party.Studio.Stage;

namespace Party.Studio.Controls;

/// <summary>A private editing overlay. It never enters a stage, an output window or an export.</summary>
internal sealed class AnchorGuide : FrameworkElement
{
    private static readonly Pen Border = Art.Stroke(Art.Ink, 8);
    private static readonly Pen White = Art.Stroke(Brushes.White, 5);
    private static readonly Brush Selected = Art.Brush(0x683DF3);
    private static readonly Pen Link = Art.Stroke(Art.Ink, 6);
    private static readonly Pen CenterLine = Art.Stroke(Brushes.White, 2);
    private static readonly Typeface Numbers = new("Segoe UI Bold");
    public Point[] Points { get; set; } = [];
    public int SelectedIndex { get; set; }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        for (int i = 0; i < Points.Length; i += 2)
        {
            dc.DrawLine(Link, Points[i], Points[i + 1]);
            dc.DrawLine(CenterLine, Points[i], Points[i + 1]);
        }
        // The active marker stays visible even when a finger is very small.
        for (int i = 1; i <= Points.Length; i++)
        {
            int index = (i + SelectedIndex) % Points.Length;
            var p = Points[index];
            bool active = index == SelectedIndex;
            bool moving = active && IsMouseCaptured;
            double radius = active ? 22 : 17;
            Brush? fill = moving ? null : active ? Selected : Art.Ink;
            void Mark(Pen pen)
            {
                if (index % 2 == 0)
                    dc.DrawEllipse(fill, pen, p, radius, radius);
                else
                    dc.DrawRoundedRectangle(fill, pen, new Rect(p.X - radius, p.Y - radius,
                        radius * 2, radius * 2), 7, 7);
            }
            Mark(Border);
            Mark(White);
            if (moving)
            {
                dc.DrawEllipse(Selected, CenterLine, p, 4, 4);
                continue;
            }
            var number = new FormattedText((index + 1).ToString(CultureInfo.InvariantCulture),
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Numbers, active ? 27 : 22, Brushes.White,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(number, new Point(p.X - number.Width / 2, p.Y - number.Height / 2));
        }
    }
}
