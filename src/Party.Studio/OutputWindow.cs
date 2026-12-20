using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Party.Studio.Stage;

namespace Party.Studio;

internal sealed class OutputWindow : Window
{
    private readonly StageSurface surface;

    public OutputWindow(StageScene scene, DisplayMode mode, double fraction)
    {
        if (mode is not (DisplayMode.Camera or DisplayMode.Green or DisplayMode.Blue))
            throw new ArgumentOutOfRangeException(nameof(mode));

        Title = "Middle Finger Detection - Output";
        AutomationProperties.SetName(this, Title);
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Background = mode switch { DisplayMode.Green => Brushes.Lime, DisplayMode.Blue => Brushes.Blue, _ => Brushes.Black };
        var area = SystemParameters.WorkArea;
        Width = Math.Min(area.Width * fraction, area.Height * 16 / 9);
        Height = Width * 9 / 16;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        surface = new StageSurface { Scene = scene, Mode = mode };
        Content = new Viewbox { Child = surface, Stretch = Stretch.Uniform };
    }

    public void RenderFrame() => surface.InvalidateVisual();

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
            WindowState = WindowState == WindowState.Normal ? WindowState.Maximized : WindowState.Normal;
        else if (WindowState == WindowState.Normal && e.LeftButton == MouseButtonState.Pressed)
            DragMove();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
            Close();
        else
            base.OnKeyDown(e);
    }
}
