using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Party.Core;
using Party.Studio.Stage;

namespace Party.Studio;

internal enum DialogPage { Help, Settings, Output }

internal partial class PanelDialog : Window
{
    private static readonly int[] Times = [180, 300, 500, 800];

    public PanelDialog(DialogPage page, StudioProfile profile)
    {
        InitializeComponent();
        MaxHeight = Math.Max(390, SystemParameters.WorkArea.Height - 60);
        switch (page)
        {
            case DialogPage.Settings:
                Title = "設定";
                Preferences.Visibility = Visibility.Visible;
                Hold.SelectedIndex = Array.IndexOf(Times, profile.HoldMs);
                Economy.IsChecked = profile.Economy;
                Reduce.IsChecked = profile.ReducedMotion;
                Accept.Content = "設定を保存";
                break;
            case DialogPage.Output:
                Title = "出力ウィンドウ";
                OutputOptions.Visibility = Visibility.Visible;
                Accept.Content = "出力を開く";
                UpdateHint();
                break;
            default:
                Title = "使い方";
                Guide.Visibility = Visibility.Visible;
                HoldHelp.Text = $"カメラを選んで開始し、手首から指先まで映して約 {profile.HoldMs / 1000d:0.##} 秒キープします。" +
                    "続けて同じ演出を出すときは一度ポーズを解いてください。両手で異なるポーズを出すと反応しません。";
                Version.Text = $"Middle Finger Detection   ·   v{GetType().Assembly.GetName().Version?.ToString(3)}";
                if (GetType().Assembly.GetManifestResourceInfo("Party.Notices") is not null)
                    Licenses.Visibility = Visibility.Visible;
                break;
        }
    }

    public DisplayMode Mode => Source.SelectedIndex switch
    {
        1 => DisplayMode.Blue,
        2 => DisplayMode.Camera,
        _ => DisplayMode.Green,
    };

    public double OutputFraction => OutputSize.SelectedIndex switch { 0 => 0.4, 2 => 0.85, _ => 0.6 };

    public void Apply(StudioProfile profile)
    {
        profile.HoldMs = Times[Hold.SelectedIndex];
        profile.Economy = Economy.IsChecked == true;
        profile.ReducedMotion = Reduce.IsChecked == true;
    }

    private void SourceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SourceHint is not null)
            UpdateHint();
    }

    private void UpdateHint()
    {
        SourceHint.Text = Mode == DisplayMode.Camera
            ? "カメラを開始すると映像も出力されます。オフの間は黒背景になります。"
            : "カメラ映像は出力しません。OBS のクロマキーで背景色を抜いてください。";
        SourceHint.Foreground = (System.Windows.Media.Brush)FindResource(Mode == DisplayMode.Camera ? "Danger" : "Muted");
    }

    private void ShowNotices(object sender, RoutedEventArgs e)
    {
        using var stream = GetType().Assembly.GetManifestResourceStream("Party.Notices")!;
        using var reader = new StreamReader(stream);
        var text = new TextBox
        {
            IsReadOnly = true,
            IsUndoEnabled = false,
            Padding = new Thickness(16),
            FontSize = 14,
            Text = reader.ReadToEnd(),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        var info = new Window
        {
            Owner = this,
            Title = "Middle Finger Detection · ライセンス",
            Width = Math.Min(820, SystemParameters.WorkArea.Width - 40),
            Height = Math.Min(650, SystemParameters.WorkArea.Height - 40),
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = text,
            ShowInTaskbar = false,
        };
        AutomationProperties.SetName(info, info.Title);
        AutomationProperties.SetName(text, "ライセンス本文");
        info.PreviewKeyDown += (_, key) =>
        {
            if (key.Key == System.Windows.Input.Key.Escape)
                info.Close();
        };
        info.ShowDialog();
    }

    private void Submit(object sender, RoutedEventArgs e) => DialogResult = true;
}
