using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;

namespace Party.Studio;

internal partial class MainWindow
{
    private void ToggleOutput(object sender, RoutedEventArgs e)
    {
        if (output is not null)
        {
            output.Close();
            return;
        }
        var dialog = new PanelDialog(DialogPage.Output, profile) { Owner = this };
        if (dialog.ShowDialog() != true)
            return;
        output = new OutputWindow(scene, dialog.Mode, dialog.OutputFraction);
        output.Closed += (_, _) =>
        {
            output = null;
            OutputButton.Background = (Brush)FindResource("Ink");
            OutputLabel.Text = "出力ウィンドウ";
            OutputIcon.Kind = "Output";
            AutomationProperties.SetName(OutputButton, OutputLabel.Text);
            KeyHint.Text = "数字キー 1 ～ 6 で再生";
        };
        output.PreviewKeyDown += (_, key) =>
        {
            if (key.Key is not (System.Windows.Input.Key.Escape or System.Windows.Input.Key.F1 or System.Windows.Input.Key.F11))
                OnShortcut(this, key);
        };
        OutputButton.Background = (Brush)FindResource("Danger");
        OutputLabel.Text = "出力を閉じる";
        OutputIcon.Kind = "Stop";
        AutomationProperties.SetName(OutputButton, OutputLabel.Text);
        KeyHint.Text = "数字キー 1 ～ 6 で出力にも再生";
        output.Show();
    }

    private void ShowSettings(object sender, RoutedEventArgs e)
    {
        var dialog = new PanelDialog(DialogPage.Settings, profile) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            dialog.Apply(profile);
            ApplyPreferences();
            ClearDetection();
            Redraw();
            Changed();
        }
    }

    private void ShowHelp(object sender, RoutedEventArgs e) => new PanelDialog(DialogPage.Help, profile)
    {
        Owner = this,
    }.ShowDialog();
}
