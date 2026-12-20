using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Party.Studio.Controls;

internal sealed class PreviewBox : Decorator
{
    protected override Size ArrangeOverride(Size arrangeSize)
    {
        double width = Math.Min(arrangeSize.Width, arrangeSize.Height * 16 / 9);
        double height = width * 9 / 16;
        var rect = new Rect((arrangeSize.Width - width) / 2, (arrangeSize.Height - height) / 2, width, height);
        Child?.Arrange(rect);
        Clip = new RectangleGeometry(rect, 18, 18);
        return arrangeSize;
    }
}
