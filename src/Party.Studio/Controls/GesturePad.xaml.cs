using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Party.Core;
using Party.Studio.Stage;

namespace Party.Studio.Controls;

internal partial class GesturePad : RadioButton
{
    private static readonly Brush Selected = Art.Brush(0x683DF3);
    private static readonly Brush Normal = Art.Brush(0xEDF0F6);
    private static readonly Brush Number = Art.Brush(0x656578);

    public GesturePad(Gesture gesture, int key)
    {
        InitializeComponent();
        Gesture = gesture;
        Label.Text = gesture.Name();
        First.Source = Art.Hand(gesture);
        if (gesture == Gesture.DoubleMiddle)
        {
            First.Margin = new(0, 0, 26, 0);
            First.Width = 50;
            Second.Source = First.Source;
            Second.Visibility = Visibility.Visible;
        }
        Shortcut.Text = key.ToString(CultureInfo.InvariantCulture);
        AutomationProperties.SetName(this, gesture.Name());
        AutomationProperties.SetAutomationId(this, "Pad" + gesture);
        ToolTip = $"{gesture.Guide()}（{key} キーで再生）";
    }

    public Gesture Gesture { get; }

    public void SetAutomatic(bool enabled) => DisabledMark.Visibility = enabled ? Visibility.Collapsed : Visibility.Visible;

    public void SetProgress(double progress) => Fill.ScaleX = progress;

    public void Compact(bool compact)
    {
        Illustration.Height = compact ? 39 : 50;
        KeyCap.Margin = compact ? new(4, 4, 0, 0) : new(8, 8, 0, 0);
    }

    protected override void OnChecked(RoutedEventArgs e)
    {
        KeyCap.Background = Selected;
        Shortcut.Foreground = Brushes.White;
        base.OnChecked(e);
    }

    protected override void OnUnchecked(RoutedEventArgs e)
    {
        KeyCap.Background = Normal;
        Shortcut.Foreground = Number;
        base.OnUnchecked(e);
    }
}
