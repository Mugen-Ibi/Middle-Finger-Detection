using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Party.Core;
using Party.Studio.Stage;

namespace Party.Studio.Controls;

internal partial class ReactionEditor : UserControl
{
    private readonly Dictionary<Effect, RadioButton> effects = [];
    private readonly Dictionary<Tint, RadioButton> swatches = [];
    private bool loading = true;

    public ReactionEditor()
    {
        InitializeComponent();
        Caption.MaxLength = Reaction.MaxCaptionLength;
        FingerBox.ItemsSource = Enum.GetValues<FingerStyle>().Select(Labels.Name);
        foreach (Effect effect in Enum.GetValues<Effect>())
        {
            var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var icon = new Image { Source = Art.Symbol(effect), Width = 32, Height = 32 };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
            content.Children.Add(icon);
            content.Children.Add(new TextBlock
            {
                Text = effect.Name(),
                FontSize = 12,
                Margin = new(0, 4, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
            });
            var button = new RadioButton
            {
                Style = (Style)FindResource("Tile"),
                GroupName = "Effect",
                Margin = new Thickness(4),
                Content = content,
                Height = 74,
            };
            AutomationProperties.SetName(button, effect.Name());
            AutomationProperties.SetAutomationId(button, "Effect" + effect);
            button.Checked += OnControlChanged;
            Effects.Children.Add(button);
            effects.Add(effect, button);
        }

        foreach (Tint tint in Enum.GetValues<Tint>())
        {
            var button = new RadioButton
            {
                Style = (Style)FindResource("Swatch"),
                GroupName = "Tint",
                Background = Art.Color(tint),
                Foreground = tint is Tint.Amber or Tint.White or Tint.Mint ? Art.Ink : Brushes.White,
                ToolTip = tint.Name(),
            };
            AutomationProperties.SetName(button, tint.Name());
            AutomationProperties.SetAutomationId(button, "Color" + tint);
            button.Checked += OnControlChanged;
            swatches.Add(tint, button);
            Swatches.Children.Add(button);
        }
        SizeChanged += (_, _) => LayoutFields();
    }

    private void LayoutFields()
    {
        bool medium = ActualHeight < 742;
        bool shortPanel = ActualHeight < 687;
        bool small = ActualHeight < 614;
        double gap = small ? 7 : shortPanel ? 10 : medium ? 12 : 15;
        DockPanel.SetDock(FingerLabel, medium ? Dock.Left : Dock.Top);
        DockPanel.SetDock(ColorLabel, shortPanel ? Dock.Left : Dock.Top);
        Header.Margin = shortPanel ? new Thickness(18, 7, 14, 6) : new Thickness(24, 16, 16, 10);
        PoseCard.Padding = new(13, shortPanel ? 4 : 8, 13, shortPanel ? 4 : 8);
        InspectorScroll.Padding = shortPanel ? new Thickness(18, 0, 18, 0) : new Thickness(24, 0, 24, 0);
        Actions.Margin = shortPanel ? new Thickness(18, 8, 18, 12) : new Thickness(24, 14, 24, 21);
        Hint.Visibility = small ? Visibility.Collapsed : Visibility.Visible;
        PoseCard.ToolTip = Hint.Text;
        FingerLabel.Margin = medium ? new Thickness(0, 0, 18, 0) : new Thickness(0, 0, 0, 8);
        ColorLabel.Margin = shortPanel ? new Thickness(0, 0, 13, 0) : new Thickness(0, 0, 0, 8);
        FxLabel.Margin = new(0, gap, 0, shortPanel ? 3 : 6);
        CaptionLabel.Margin = new(0, gap, 0, shortPanel ? 5 : 8);
        ColorRow.Margin = FollowTools.Margin = new(0, gap, 0, 0);
        TimeLabel.Margin = new(0, gap, 0, 0);
        Grid.SetRow(Duration, small ? 0 : 1);
        Duration.Margin = small ? new Thickness(70, 0, 55, 0) : new Thickness(0, 4, 0, 0);
        FingerBox.Height = Caption.Height = shortPanel ? 36 : 42;
        foreach (var button in effects.Values)
            button.Height = small ? 58 : shortPanel ? 65 : medium ? 70 : 74;
        foreach (var button in swatches.Values)
            button.Width = button.Height = shortPanel ? 30 : 34;
    }

    public Gesture Selected { get; private set; } = Gesture.Middle;
    public Reaction Current { get; private set; } = Reaction.Default(Gesture.Middle);
    public event EventHandler? Edited;
    public event EventHandler? TryRequested;
    public event EventHandler? ExportRequested;

    public void Select(Gesture pose, Reaction reaction)
    {
        loading = true;
        Selected = pose;
        Current = reaction;
        Pose.Text = pose.Name();
        Hint.Text = pose.Guide();
        PoseCard.ToolTip = Hint.Text;
        Enabled.IsChecked = reaction.Enabled;
        Caption.IsUndoEnabled = false;
        Caption.Text = reaction.Caption;
        Caption.IsUndoEnabled = true;
        effects[reaction.Effect].IsChecked = true;
        swatches[reaction.Tint].IsChecked = true;
        FollowTools.Visibility = pose is Gesture.Middle or Gesture.DoubleMiddle ? Visibility.Visible : Visibility.Collapsed;
        FingerBox.SelectedIndex = (int)reaction.Finger;
        Duration.Value = reaction.DurationMs / 1000d;
        UpdateLabels();
        InspectorScroll.ScrollToTop();
        loading = false;
    }

    private void Reset(object sender, RoutedEventArgs e)
    {
        Select(Selected, Reaction.Default(Selected));
        Edited?.Invoke(this, EventArgs.Empty);
    }

    private void OnControlChanged(object sender, RoutedEventArgs e)
    {
        if (loading)
            return;
        Current = new Reaction(Enabled.IsChecked == true, Caption.Text,
            effects.First(p => p.Value.IsChecked == true).Key, (FingerStyle)FingerBox.SelectedIndex,
            swatches.First(p => p.Value.IsChecked == true).Key, (int)(Duration.Value * 1000));
        UpdateLabels();
        Edited?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateLabels()
    {
        CharacterCount.Text = $"{Caption.Text.Length} / {Caption.MaxLength}";
        DurationText.Text = $"{Duration.Value:F1} 秒";
    }

    private void TryClicked(object sender, RoutedEventArgs e) => TryRequested?.Invoke(this, EventArgs.Empty);
    private void ExportClicked(object sender, RoutedEventArgs e) => ExportRequested?.Invoke(this, EventArgs.Empty);
}
