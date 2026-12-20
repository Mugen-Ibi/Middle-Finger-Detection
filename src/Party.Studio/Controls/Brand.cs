using System.Windows;
using System.Windows.Media;
using Party.Studio.Stage;

namespace Party.Studio.Controls;

// The window mark and the Windows shell icon share the same outline.
internal sealed class Brand : FrameworkElement
{
    private static readonly Geometry Hand = Art.Shape(
        "M18,30 L18,24 C18,15 26,15 27,21 L27,9 C27,0 38,0 38,9 L38,21 C39,15 48,16 48,24 L48,27 " +
        "C50,22 58,23 58,31 L58,39 Q57,59 36,60 Q24,61 16,52 L5,37 C0,29 10,24 15,30 L18,33 Z");
    private static readonly Geometry Star = Art.Shape("M9,4 L11,11 17,13 11,15 9,22 7,15 1,13 7,11 Z");
    private static readonly Brush Purple = Art.Brush(0x6938F5);

    protected override void OnRender(DrawingContext dc)
    {
        dc.PushTransform(new ScaleTransform(ActualWidth / 64, ActualHeight / 64));
        dc.PushTransform(new RotateTransform(9, 32, 32));
        dc.DrawGeometry(Purple, null, Hand);
        dc.DrawEllipse(Brushes.White, null, new Point(31, 37), 2.9, 4.4);
        dc.DrawEllipse(Brushes.White, null, new Point(44, 37), 2.9, 4.4);
        dc.PushTransform(new TranslateTransform(-1, 2));
        dc.DrawGeometry(Art.Coral, null, Star);
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }
}
