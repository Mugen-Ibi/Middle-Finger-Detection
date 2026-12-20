using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Party.Core;
using Party.Studio.Capture;
using Party.Studio.Stage;

namespace Party.Studio;

internal partial class AnchorWindow : Window
{
    private readonly Fingers initial;
    private readonly FingerStyle style;
    private Vector offset;

    public AnchorWindow(Fingers tips, Fingers initial, FingerStyle style, Photo? reference)
    {
        InitializeComponent();
        this.initial = initial;
        this.style = style;
        Width = Math.Min(Width, Math.Max(610, SystemParameters.WorkArea.Width - 50));
        Height = Math.Min(Height, Math.Max(400, SystemParameters.WorkArea.Height - 50));
        Preview.Mode = reference is null ? DisplayMode.Transparent : DisplayMode.Studio;
        Preview.Scene = new StageScene { Photo = reference, TipStyle = style, ReducedMotion = true };
        Guide.IsMouseCapturedChanged += (_, _) => ShowEffects();
        Effects.Checked += (_, _) => ShowEffects();
        Effects.Unchecked += (_, _) => ShowEffects();
        LoadPoints(tips);
        for (int i = 0; i < Guide.Points.Length; i++)
        {
            int index = i;
            string part = i % 2 == 0 ? "指先" : "付け根";
            string side = !tips.Right.HasValue ? "" : i < 2 ? "左の" : "右の";
            var choice = new RadioButton
            {
                Style = (Style)FindResource("Tile"),
                Width = 99,
                Margin = new Thickness(4, 0, 4, 0),
                Content = new TextBlock
                {
                    Text = $"{i + 1}  {side}{part}",
                    FontSize = 13,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            AutomationProperties.SetName(choice, side + part);
            AutomationProperties.SetAutomationId(choice, $"Anchor{i + 1}");
            choice.Checked += (_, _) =>
            {
                Guide.SelectedIndex = index;
                Guide.InvalidateVisual();
            };
            Choices.Children.Add(choice);
        }
        SelectPoint(0);
    }

    internal Fingers Result => new(new(Guide.Points[1], Guide.Points[0]),
        Guide.Points.Length == 4 ? new(Guide.Points[3], Guide.Points[2]) : null);

    private void LoadPoints(Fingers tips)
    {
        if (tips.Left is not Finger first)
            throw new ArgumentException("At least one fingertip is required.", nameof(tips));
        Guide.Points = tips.Right is Finger second
            ? [first.Tip, first.Base, second.Tip, second.Base] : [first.Tip, first.Base];
        Refresh();
    }

    private void Refresh()
    {
        Preview.Scene!.Fingers = Result;
        Preview.InvalidateVisual();
        Guide.InvalidateVisual();
        Reset.IsEnabled = Result != initial;
    }

    private void Restore(object sender, RoutedEventArgs e) => LoadPoints(initial);

    private void ShowEffects()
    {
        Preview.Scene!.TipStyle = Effects.IsChecked == true && !Guide.IsMouseCaptured ? style : FingerStyle.None;
        Guide.InvalidateVisual();
        Preview.InvalidateVisual();
    }

    private void SelectPoint(int index) => ((RadioButton)Choices.Children[index]).IsChecked = true;

    internal void Place(Point p)
    {
        Guide.Points[Guide.SelectedIndex] = new(Math.Clamp(p.X, 0, 1280), Math.Clamp(p.Y, 0, 720));
        Refresh();
    }

    // The guide sits inside the same Viewbox as the stage. WPF handles letterboxing and DPI.
    internal void Pick(Point position)
    {
        int closest = Guide.SelectedIndex;
        double distance = (position - Guide.Points[closest]).Length;
        for (int i = 0; i < Guide.Points.Length; i++)
        {
            double gap = (position - Guide.Points[i]).Length;
            if (gap < distance)
            {
                closest = i;
                distance = gap;
            }
        }

        if (distance <= 32)
        {
            SelectPoint(closest);
            offset = Guide.Points[closest] - position;
        }
        else
        {
            offset = default;
            Place(position);
        }
    }

    private void BeginMove(object sender, MouseButtonEventArgs e)
    {
        Pick(e.GetPosition(Guide));
        Guide.CaptureMouse();
        e.Handled = true;
    }

    private void Drag(object sender, MouseEventArgs e)
    {
        if (Guide.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed)
            Place(e.GetPosition(Guide) + offset);
    }

    private void EndMove(object sender, MouseButtonEventArgs e) => Guide.ReleaseMouseCapture();

    private void OnShortcut(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers is not (ModifierKeys.None or ModifierKeys.Shift))
            return;
        int index = e.Key switch
        {
            >= Key.D1 and <= Key.D4 => e.Key - Key.D1,
            >= Key.NumPad1 and <= Key.NumPad4 => e.Key - Key.NumPad1,
            _ => -1,
        };
        if (index >= 0 && index < Guide.Points.Length)
        {
            SelectPoint(index);
            e.Handled = true;
            return;
        }

        var move = e.Key switch
        {
            Key.Left => new Vector(-1, 0),
            Key.Right => new Vector(1, 0),
            Key.Up => new Vector(0, -1),
            Key.Down => new Vector(0, 1),
            _ => default,
        };
        if (move != default)
        {
            Place(Guide.Points[Guide.SelectedIndex] + move * (Keyboard.Modifiers == ModifierKeys.Shift ? 10 : 1));
            e.Handled = true;
        }
    }

    private void Accept(object sender, RoutedEventArgs e) => DialogResult = true;
}
