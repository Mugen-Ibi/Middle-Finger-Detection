using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Party.Studio.Controls;

internal sealed class Icon : Control
{
    // Stroked on a common 24-unit grid so controls don't depend on a particular Windows symbol font.
    private static readonly Dictionary<string, string> Paths = new(StringComparer.Ordinal)
    {
        ["Camera"] = "M4,5 H13 Q15,5 15,7 V17 Q15,19 13,19 H4 Q2,19 2,17 V7 Q2,5 4,5 M15,10 L22,6 V18 L15,14",
        ["Refresh"] = "M4,11 A8,8 0 0 1 18,6 L20,9 M20,4 V9 H15 M20,13 A8,8 0 0 1 6,18 L4,15 M4,20 V15 H9",
        ["Mirror"] = "M12,2 V5 M12,9 V15 M12,19 V22 M8,5 L2,18 H8 Z M16,5 L22,18 H16 Z",
        ["Joints"] = "M5,15 V9 M3,5 A2,2 0 1 0 7,5 A2,2 0 1 0 3,5 M3,18 A2,2 0 1 0 7,18 A2,2 0 1 0 3,18 M19,14 V9 M17,5 A2,2 0 1 0 21,5 A2,2 0 1 0 17,5 M17,18 A2,2 0 1 0 21,18 A2,2 0 1 0 17,18 M7,6 L17,17 M7,17 L17,6",
        ["Sound"] = "M3,9 H7 L12,5 V19 L7,15 H3 Z M16,8 Q20,12 16,16 M19,5 Q25,12 19,19",
        ["Mute"] = "M3,9 H7 L12,5 V19 L7,15 H3 Z M16,9 L22,15 M22,9 L16,15",
        ["Monitor"] = "M4,4 H20 Q22,4 22,6 V15 Q22,17 20,17 H4 Q2,17 2,15 V6 Q2,4 4,4 M12,17 V21 M8,21 H16",
        ["Output"] = "M12,4 H5 A2,2 0 0 0 3,6 V18 A2,2 0 0 0 5,20 H18 A2,2 0 0 0 20,18 V12 M11,13 L21,3 M15,3 H21 V9",
        ["Settings"] = "M9,3 L10,2 H14 L15,5 17,6 20,5 22,9 20,11 V13 L22,15 20,19 17,18 15,19 14,22 H10 L9,19 7,18 4,19 2,15 4,13 V11 L2,9 4,5 7,6 9,5 Z M8.5,12 A3.5,3.5 0 1 0 15.5,12 A3.5,3.5 0 1 0 8.5,12",
        ["Help"] = "M2,12 A10,10 0 1 0 22,12 A10,10 0 1 0 2,12 M9,9 C9,5 15,5 15,9 Q15,11 13,12 Q12,12.5 12,14 M12,17 V17.3",
        ["Check"] = "M5,12 L10,17 L20,6",
        ["Shield"] = "M12,2 L21,6 V11 Q21,18 12,22 Q3,18 3,11 V6 Z M8,11 L11,14 16,9",
        ["Keyboard"] = "M3,5 H21 Q23,5 23,7 V17 Q23,19 21,19 H3 Q1,19 1,17 V7 Q1,5 3,5 M5,9 H5.1 M8.5,9 H8.6 M12,9 H12.1 M15.5,9 H15.6 M19,9 H19.1 M5,12 H5.1 M8.5,12 H8.6 M12,12 H12.1 M15.5,12 H15.6 M19,12 H19.1 M8.5,15 H15.5",
        ["Close"] = "M5,5 L19,19 M5,19 L19,5",
        ["Minimize"] = "M4,12 H20",
        ["Maximize"] = "M5,4 H19 Q20,4 20,5 V19 Q20,20 19,20 H5 Q4,20 4,19 V5 Q4,4 5,4",
        ["Restore"] = "M8,7 V4 H20 V16 H17 M4,8 H16 V20 H4 Z",
        ["Pause"] = "M8,5 V19 M16,5 V19",
        ["Play"] = "M6,4 Q6,2 8,3 L21,11 Q22,12 21,13 L8,21 Q6,22 6,20 Z",
        ["Stop"] = "M4,6 Q4,4 6,4 H18 Q20,4 20,6 V18 Q20,20 18,20 H6 Q4,20 4,18 Z",
        ["Save"] = "M12,2 V15 M7,10 L12,15 17,10 M3,15 V19 Q3,21 5,21 H19 Q21,21 21,19 V15",
        ["Reset"] = "M4,10 A8.4,8.4 0 1 1 5,17 M4,4 V10 H10",
        ["Arrow"] = "M6,9 L12,15 18,9",
        ["Expand"] = "M4,10 V4 H10 M14,4 H20 V10 M20,14 V20 H14 M10,20 H4 V14",
        ["Shrink"] = "M10,4 V10 H4 M20,10 H14 V4 M4,14 H10 V20 M14,20 V14 H20",
        ["Picture"] = "M5,3 H19 Q21,3 21,5 V19 Q21,21 19,21 H5 Q3,21 3,19 V5 Q3,3 5,3 M3,17 L9,11 13,15 17,12 21,16 M15,8 A1,1 0 1 0 17,8 A1,1 0 1 0 15,8",
        ["Info"] = "M2,12 A10,10 0 1 0 22,12 A10,10 0 1 0 2,12 M12,11 V17 M12,7 V7.1",
        ["Spark"] = "M10,4 Q11,12 19,13 Q11,14 10,22 Q9,14 1,13 Q9,12 10,4 M19,2 V8 M16,5 H22",
        ["Back"] = "M21,12 H3 M11,4 L3,12 11,20",
    };
    private static readonly Dictionary<string, Geometry> Shapes = Paths.ToDictionary(p => p.Key,
        p => Stage.Art.Shape(p.Value), StringComparer.Ordinal);

    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(string),
        typeof(Icon), new FrameworkPropertyMetadata("Check", FrameworkPropertyMetadataOptions.AffectsRender));

    public Icon()
    {
        Width = Height = 19;
        Focusable = false;
        IsHitTestVisible = false;
    }

    public string Kind
    {
        get => (string)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!Shapes.TryGetValue(Kind, out var shape))
            return;
        bool filled = Kind is "Play" or "Stop";
        double stroke = Kind switch
        {
            "Check" => 2.8,
            "Pause" => 4,
            _ => 1.85,
        };
        dc.PushTransform(new ScaleTransform(ActualWidth / 24, ActualHeight / 24));
        dc.DrawGeometry(filled ? Foreground : null, filled ? null : Stage.Art.Stroke(Foreground, stroke), shape);
        dc.Pop();
    }
}
