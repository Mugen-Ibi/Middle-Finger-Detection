using System.ComponentModel;
using System.Globalization;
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

internal partial class ClipWindow : Window
{
    private readonly string file;
    private readonly StudioProfile profile;
    private readonly bool reducedMotion;
    private readonly ClipBuffer footage = new();
    private readonly Func<SaveFileDialog, bool> chooseFile;
    private readonly DispatcherTimer scrub = new() { Interval = TimeSpan.FromMilliseconds(220) };
    private readonly DispatcherTimer player = new() { Interval = TimeSpan.FromMilliseconds(20) };
    private ClipSource? source;
    private ClipSequence? clip;
    private CancellationTokenSource? work;
    private bool closing;
    private bool updating;
    private bool refreshing;
    private long started;
    private int offset;

    public ClipWindow(string file, StudioProfile profile, bool reducedMotion, Func<SaveFileDialog, bool>? chooseFile = null)
    {
        this.file = file;
        this.profile = profile;
        this.reducedMotion = reducedMotion;
        this.chooseFile = chooseFile ?? (picker => picker.ShowDialog(this) == true);
        InitializeComponent();
        Height = Math.Min(Height, Math.Max(425, SystemParameters.WorkArea.Height - 52));
        Width = Math.Min(Width, Math.Max(620, SystemParameters.WorkArea.Width - 44));
        FileLabel.Text = Path.GetFileName(file);
        scrub.Tick += Refresh;
        player.Tick += Advance;
        Format.SelectionChanged += (_, _) => ShowSummary();
    }

    private TimeSpan StartTime => TimeSpan.FromSeconds(Start.Value);
    private int Frames => (int)Math.Min((Length.SelectedIndex + 1) * ClipSequence.FrameRate,
        Math.Ceiling((source!.Duration - StartTime).TotalSeconds * ClipSequence.FrameRate - 1e-6));

    private async void Open(object sender, RoutedEventArgs e)
    {
        await RunAsync("動画を読み込んでいます", async (_, token) =>
        {
            var opened = await Task.Run(() => ClipSource.OpenAsync(file, token), token);
            var first = await Task.Run(() => opened.PreviewAsync(TimeSpan.Zero, token), token);
            source = opened;
            int seconds = Math.Min(ClipSequence.MaxSeconds, (int)Math.Ceiling(opened.Duration.TotalSeconds - 0.01));
            for (int i = 1; i <= seconds; ++i)
                Length.Items.Add($"{Math.Min(i, opened.Duration.TotalSeconds):0.##} 秒");
            Length.SelectedIndex = Math.Min(seconds, 3) - 1;
            UpdateRange();
            Length.SelectionChanged += (_, _) => UpdateRange();
            Start.ValueChanged += (_, _) => SchedulePreview();
            Preview.Scene = new StageScene { Photo = first };
            Preview.InvalidateVisual();
            Placeholder.Visibility = Visibility.Collapsed;
            ShowTrim();
        });
    }

    private void UpdateRange()
    {
        double remaining = source!.Duration.TotalSeconds - (Length.SelectedIndex + 1);
        Start.IsEnabled = remaining > 0.01;
        Start.Maximum = Start.IsEnabled ? remaining : 1;
        Start.Opacity = Start.IsEnabled ? 1 : 0.35;
        if (!Start.IsEnabled)
            Start.Value = 0;
        StartLabel.Text = StartTime.ToString(@"mm\:ss\.f", CultureInfo.InvariantCulture);
    }

    private void SchedulePreview()
    {
        StartLabel.Text = StartTime.ToString(@"mm\:ss\.f", CultureInfo.InvariantCulture);
        scrub.Stop();
        scrub.Start();
    }

    private async void Refresh(object? sender, EventArgs e)
    {
        if (refreshing)
            return;
        scrub.Stop();
        if (work is not null || source is null || clip is not null || closing)
            return;
        var time = StartTime;
        refreshing = true;
        Analyze.IsEnabled = false;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            var frame = await Task.Run(() => source.PreviewAsync(time, timeout.Token), timeout.Token);
            if (!closing && time == StartTime && clip is null)
            {
                Preview.Scene = new StageScene { Photo = frame };
                Preview.InvalidateVisual();
            }
        }
        catch (Exception)
        {
            if (!closing)
                Message("この位置の映像を取得できません。開始位置を変更してください。", error: true);
        }
        finally
        {
            refreshing = false;
            if (!closing)
                Analyze.IsEnabled = work is null;
        }
    }

    private void ShowTrim()
    {
        Badge.Text = "開始位置";
        Message("最長 5 秒の区間を選択", "オンにしたジェスチャーを認識します。映像は手元だけに表示されます。");
    }

    private async void AnalyzeClicked(object sender, RoutedEventArgs e)
    {
        if (work is not null || source is null || refreshing)
            return;
        scrub.Stop();
        var time = StartTime;
        int count = Frames;
        await RunAsync("手の動きを認識しています", async (progress, token) =>
        {
            var take = await Task.Run(() => source.AnalyzeAsync(time, count, profile, progress, token), token);
            token.ThrowIfCancellationRequested();
            clip = take;
            Position.Maximum = take.Count - 1;
            ShowSummary();
            ShowFrame(reducedMotion ? take.Poster : 0);
            if (!reducedMotion)
                TogglePlayback();
        });
    }

    private void ShowSummary()
    {
        if (clip is null)
            return;
        if (!clip.HasEffects)
        {
            Message("演出が見つかりませんでした", "区間を変えるか、手元の画面で自動認識と保持時間を確認してください。");
            return;
        }
        string count = clip.Events == 0 ? "指先の演出のみ" : $"演出を {clip.Events} 回再生";
        Message($"{count}    ·    960 × 540    ·    24 fps", Format.SelectedIndex == 0
            ? "演出だけを透明な背景に保存します。元の映像や音声は含まれません。"
            : "選択した区間の映像と演出を含めて保存します。音声は含まれません。");
    }

    private void ChangeRange(object sender, RoutedEventArgs e)
    {
        Pause();
        clip = null;
        ShowTrim();
        SyncActions();
        SchedulePreview();
    }

    private void ShowFrame(int index)
    {
        if (clip is null)
            return;
        var scene = clip.At(index, footage, reducedMotion);
        Preview.Scene = scene;
        Preview.InvalidateVisual();
        Badge.Text = (scene.Live?.Pose ?? scene.Fingers.Pose).Name();
        PositionText.Text = $"{index / (double)ClipSequence.FrameRate:0.00} / {clip.Count / (double)ClipSequence.FrameRate:0.00} 秒";
        updating = true;
        Position.Value = index;
        updating = false;
    }

    private void Seek(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!updating)
        {
            Pause();
            ShowFrame((int)Position.Value);
        }
    }

    private void Advance(object? sender, EventArgs e)
    {
        if (clip is null)
            return;
        int index = (int)((offset + (CameraSession.Now - started) * ClipSequence.FrameRate / 1000) % clip.Count);
        if (index != (int)Position.Value)
            ShowFrame(index);
    }

    private void PlayClicked(object sender, RoutedEventArgs e) => TogglePlayback();

    private void TogglePlayback()
    {
        if (player.IsEnabled)
            Pause();
        else if (clip is not null)
        {
            started = CameraSession.Now;
            offset = (int)Position.Value;
            player.Start();
            PlayIcon.Kind = "Pause";
        }
    }

    private void Pause()
    {
        player.Stop();
        PlayIcon.Kind = "Play";
    }

    private async void SaveClicked(object sender, RoutedEventArgs e)
    {
        var take = clip;
        if (take is null || source is null || work is not null)
            return;
        Pause();
        bool transparent = Format.SelectedIndex == 0;
        var dialog = new SaveFileDialog
        {
            Title = transparent ? "演出の透過アニメーションを保存" : "映像と演出を含めて保存（無音）",
            Filter = transparent ? "アニメーション PNG|*.png|APNG|*.apng" : "MP4 動画|*.mp4",
            DefaultExt = transparent ? "png" : "mp4",
            FileName = transparent ? "演出レイヤー" : "演出付き動画",
            OverwritePrompt = true,
            AddToRecent = false,
        };
        if (!chooseFile(dialog))
            return;
        if (string.Equals(Path.GetFullPath(dialog.FileName), source.Path, StringComparison.OrdinalIgnoreCase))
        {
            Message("元の動画を残すために、別のファイル名を選んでください。", error: true);
            return;
        }
        await RunAsync("書き出しています", async (progress, token) =>
        {
            await ClipExport.SaveAsync(take, dialog.FileName, transparent, progress, token);
            Message(transparent ? "透過 APNG を保存しました" : "映像と演出を MP4 に保存しました", "音声は含まれません。");
        });
    }

    private async Task RunAsync(string title, Func<IProgress<int>, CancellationToken, Task> operation)
    {
        // Automation peers can also invoke a control before a synchronization
        // context is installed. Bind continuations and progress to this window.
        if (SynchronizationContext.Current is not DispatcherSynchronizationContext)
        {
            await Dispatcher.InvokeAsync(() => RunAsync(title, operation), DispatcherPriority.Normal).Task.Unwrap();
            return;
        }
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        work = stop;
        Message(title, "この PC 内で処理しています。");
        Progress.Value = 0;
        Progress.IsIndeterminate = source is null;
        Cancel.IsEnabled = true;
        SyncActions();
        try
        {
            await operation(new Progress<int>(percent =>
            {
                if (work == stop)
                    Progress.Value = percent;
            }), stop.Token);
        }
        catch (OperationCanceledException)
        {
            Message("処理を中止しました", "キャンセルされたか、処理がタイムアウトしました。");
        }
        catch (Exception ex)
        {
            string cause = source is null ? "MP4 を開けませんでした" :
                clip is null ? "区間を読み込めませんでした" : "保存できませんでした";
            string hint = source is null ? "ローカルの MP4（1 秒 ～ 10 分、512 MB まで）を選び、動画形式と Windows のコーデックを確認してください。" :
                clip is null ? "開始位置や長さを変えてみてください。" : "空き容量、保存先と Windows のコーデックを確認してください。";
            Message($"{cause}（{ex.HResult:X8}）", hint, error: true);
        }
        finally
        {
            work = null;
            SyncActions();
            if (closing)
                Close();
        }
    }

    private void Message(string status, string hint = "", bool error = false)
    {
        Status.Text = status;
        Status.Foreground = (Brush)FindResource(error ? "Danger" : "Ink");
        Hint.Text = hint;
    }

    private void SyncActions()
    {
        bool busy = work is not null;
        bool ready = clip is not null;
        Transport.IsEnabled = !busy && source is not null;
        Trim.Visibility = ready ? Visibility.Collapsed : Visibility.Visible;
        Playback.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        Analyze.Visibility = !busy && !ready ? Visibility.Visible : Visibility.Collapsed;
        Analyze.IsEnabled = source is not null && !refreshing;
        Actions.Visibility = !busy && ready ? Visibility.Visible : Visibility.Collapsed;
        Save.IsEnabled = clip?.HasEffects == true;
        Cancel.Visibility = Progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        if (!busy && source is null)
        {
            Badge.Text = "動画";
            Placeholder.Text = "動画を表示できません";
            Analyze.Visibility = Visibility.Collapsed;
            Cancel.Content = "閉じる";
            Cancel.Visibility = Visibility.Visible;
        }
    }

    private void OnShortcut(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !Format.IsDropDownOpen && !Length.IsDropDownOpen)
        {
            e.Handled = true;
            Close();
        }
    }

    private void Dismiss(object sender, RoutedEventArgs e) => Close();

    private void CancelClicked(object sender, RoutedEventArgs e)
    {
        if (source is null)
            Close();
        else
        {
            Cancel.IsEnabled = false;
            work?.Cancel();
        }
    }

    private void ClosingWindow(object? sender, CancelEventArgs e)
    {
        closing = true;
        scrub.Stop();
        Pause();
        if (work is not null)
        {
            e.Cancel = true;
            work.Cancel();
        }
        else
        {
            Preview.Scene = null;
            clip = null;
            source = null;
        }
    }
}
