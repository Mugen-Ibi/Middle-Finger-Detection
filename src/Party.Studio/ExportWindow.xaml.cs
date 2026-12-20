using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Party.Core;
using Party.Studio.Capture;
using Party.Studio.Controls;
using Party.Studio.Stage;

namespace Party.Studio;

internal partial class ExportWindow : Window
{
    private readonly Gesture pose;
    private readonly Reaction reaction;
    private readonly bool reducedMotion;
    private readonly Photo? photo;
    private readonly Fingers initial;
    private Fingers tips;
    private bool adjusted;
    private readonly Func<SaveFileDialog, bool> chooseFile;
    private readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromMilliseconds(1000d / 24) };
    private CancellationTokenSource? saving;
    private long start;

    public ExportWindow(Gesture pose, Reaction reaction, bool reducedMotion, Photo? photo = null,
        Func<SaveFileDialog, bool>? chooseFile = null)
    {
        this.pose = pose;
        this.reaction = reaction;
        this.reducedMotion = reducedMotion;
        this.photo = photo;
        this.chooseFile = chooseFile ?? (picker => picker.ShowDialog(this) == true);
        InitializeComponent();
        MaxHeight = Math.Max(390, SystemParameters.WorkArea.Height - 50);
        if (photo is not null)
        {
            Title = "演出の保存";
            Composite.Visibility = Visibility.Visible;
            Layers.Columns = 3;
        }
        if (pose is Gesture.Middle or Gesture.DoubleMiddle && reaction.Finger != FingerStyle.None)
        {
            var detected = photo?.Pose == pose ? new StageScene { Photo = photo }.PhotoTips : default;
            tips = initial = detected.Left.HasValue ? detected : Fingers.Centered(pose, photo);
        }
        Position.Maximum = reaction.DurationMs - 10;
        Position.Value = new Sticker(pose, reaction).PosterMs;
        Position.ValueChanged += (_, _) =>
        {
            if (Preview.Scene is { } scene)
            {
                scene.Now = (long)Position.Value;
                UpdateTime();
                Preview.InvalidateVisual();
            }
        };
        clock.Tick += (_, _) =>
        {
            Preview.Scene!.Now = (CameraSession.Now - start) % reaction.DurationMs;
            Preview.InvalidateVisual();
        };
        IncludeHand.IsChecked = true;
        Still.IsChecked = true;
        Closed += (_, _) => clock.Stop();
    }

    internal Sticker Design => new(pose, reaction, IncludeHand.IsChecked == true,
        IncludeHand.IsChecked == true ? default : tips, Composite.IsChecked == true ? photo : null, (int)Position.Value);

    private void UpdateTime() => Timestamp.Text = $"{Position.Value / 1000:0.00} / {reaction.DurationMs / 1000d:0.00} 秒";

    private void Changed(object sender, RoutedEventArgs e)
    {
        bool animate = Motion.IsChecked == true;
        var design = Design;
        bool includesPhoto = design.Backdrop is not null;
        Preview.Scene = design.CreateScene();
        Preview.Mode = design.Mode;
        start = CameraSession.Now;
        clock.IsEnabled = animate && !reducedMotion;
        Preview.InvalidateVisual();
        bool canAdjust = design.Anchors.Left.HasValue;
        Adjust.Visibility = canAdjust ? Visibility.Visible : Visibility.Collapsed;
        Privacy.Text = includesPhoto
            ? "写真を含めて保存します。元の写真は残ります。"
            : canAdjust ? "演出だけを透明な背景に保存します。写真は含まれません。"
                : "市松模様の部分は透明になります。カメラ映像や写真は含まれません。";
        if (canAdjust && !adjusted && photo is not null && pose != photo.Pose)
            Privacy.Text += " 指先は仮の位置です。";
        Privacy.Foreground = (Brush)FindResource(includesPhoto ? "Danger" : "Muted");
        Save.Content = includesPhoto ? "写真を含めて保存先を選択" : "保存先を選択";
        Timeline.Visibility = animate ? Visibility.Collapsed : Visibility.Visible;
        Hint.Visibility = animate ? Visibility.Visible : Visibility.Collapsed;
        UpdateTime();
        Hint.Text = $"約 {reaction.DurationMs / 1000d:0.##} 秒でループします。" +
            (reducedMotion ? "プレビューは静止画です。" : "対応アプリで再生できます。") +
            (includesPhoto ? " 写真付きの APNG は容量が大きくなる場合があります。" : "");
    }

    private void AdjustClicked(object sender, RoutedEventArgs e)
    {
        if (!Design.Anchors.Left.HasValue || saving is not null)
            return;
        clock.Stop();
        var editor = new AnchorWindow(tips, initial, reaction.Finger, photo) { Owner = this };
        if (editor.ShowDialog() == true)
        {
            tips = editor.Result;
            adjusted = tips != initial;
        }
        Changed(sender, e);
    }

    private void Cancel(object sender, RoutedEventArgs e) => Close();

    private void ExitOnEscape(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }

    private void ClosingWindow(object? sender, CancelEventArgs e)
    {
        if (saving is not null)
        {
            e.Cancel = true;
            saving.Cancel();
        }
    }

    private async void SaveClicked(object sender, RoutedEventArgs e)
    {
        if (saving is not null)
        {
            saving.Cancel();
            return;
        }

        bool animate = Motion.IsChecked == true;
        var design = Design;
        string suffix = (design.Backdrop is null ? "" : "-写真") + (animate ? "-loop" : "");
        var dialog = new SaveFileDialog
        {
            Title = design.Backdrop is not null ? "写真を含めて保存" : animate ? "動くスタンプを保存" : "静止画を保存",
            AddToRecent = false,
            Filter = animate ? "アニメーション PNG|*.png|APNG|*.apng" : "PNG 画像|*.png",
            DefaultExt = ".png",
            FileName = $"{pose.Name()}-{reaction.Effect.Name()}{suffix}",
            OverwritePrompt = true,
        };
        if (!chooseFile(dialog))
            return;
        if (string.Equals(Path.GetFullPath(dialog.FileName), photo?.SourcePath, StringComparison.OrdinalIgnoreCase))
        {
            Issue.Text = "元の写真を残すため、別のファイル名で保存してください。";
            Issue.Visibility = Visibility.Visible;
            return;
        }

        using var stop = new CancellationTokenSource();
        saving = stop;
        Issue.Visibility = Visibility.Collapsed;
        Options.IsEnabled = false;
        Progress.Value = 0;
        Progress.Visibility = Visibility.Visible;
        Save.Content = "書き出しをキャンセル";
        clock.Stop();
        bool success = false;
        try
        {
            await design.SaveAsync(dialog.FileName, animate,
                new Progress<int>(percent => Progress.Value = percent), stop.Token);
            success = true;
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            Issue.Text = "保存をキャンセルしました。";
        }
        catch (Exception)
        {
            Issue.Text = "保存できませんでした。空き容量や保存先のアクセス権を確認してください。";
        }
        finally
        {
            saving = null;
        }
        if (success)
            DialogResult = true;
        else
        {
            Progress.Visibility = Visibility.Collapsed;
            Issue.Visibility = Visibility.Visible;
            Options.IsEnabled = true;
            Changed(this, e);
        }
    }
}
