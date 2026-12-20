using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Party.Core;
using Party.Studio.Capture;
using Party.Studio.Controls;
using Party.Studio.Stage;

namespace Party.Studio;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001",
    Justification = "The WPF window owns its resources until OnClosing cancels capture and disposes both fields.")]
internal partial class MainWindow : Window
{
    private readonly ProfileStore store;
    private readonly Func<CancellationToken, Task<CameraDevice[]>> discover;
    private readonly Func<ICameraSession> createSession;
    private readonly StudioProfile profile;
    private readonly StageScene scene = new();
    private readonly ReactionAudio audio = new();
    private readonly Dictionary<Gesture, GesturePad> pads = [];
    private readonly CancellationTokenSource lifetime = new();
    private readonly DispatcherTimer pulse = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly DispatcherTimer save = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly DispatcherTimer toast = new() { Interval = TimeSpan.FromSeconds(4) };
    private readonly DispatcherTimer audition = new() { Interval = TimeSpan.FromMilliseconds(170) };
    private bool closing;
    private bool ready;
    private bool focus;
    private bool dirty;
    private bool compact;
    private bool saveAllowed = true;
    private WindowState restoreState;
    private OutputWindow? output;

    public MainWindow(ProfileStore store, Func<CancellationToken, Task<CameraDevice[]>>? findDevices = null,
        Func<ICameraSession>? createSession = null)
    {
        this.store = store;
        discover = findDevices ?? CameraCatalog.FindAsync;
        this.createSession = createSession ?? (() => new CameraSession());
        InitializeComponent();
        try
        {
            profile = store.Read();
            if (store.Recovered)
                Notify("設定を読み込めないため、元のファイルを .bak で残して初期設定に戻しました。");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            profile = new();
            saveAllowed = false;
            Notify("設定を読み込めません。元のファイルを保護するため、このセッションでは保存を停止します。");
        }

        var area = SystemParameters.WorkArea;
        Width = Math.Min(Width, area.Width - 28);
        Height = Math.Min(Height, area.Height - 26);
        Preview.Scene = scene;
        int index = 0;
        foreach (var pose in StudioProfile.Pads)
        {
            var pad = new GesturePad(pose, ++index) { Style = (Style)FindResource("Tile") };
            pad.SetAutomatic(profile.Reactions[pose].Enabled);
            pad.Checked += (_, _) => Select(pose);
            pads.Add(pose, pad);
            Pads.Children.Add(pad);
        }
        MirrorButton.IsChecked = profile.Mirror;
        scene.Mirror = profile.Mirror;
        ApplyPreferences();
        pads[Gesture.Middle].IsChecked = true;
        toast.Tick += (_, _) =>
        {
            toast.Stop();
            Notification.Visibility = Visibility.Collapsed;
        };
        save.Tick += (_, _) => SaveChanges();
        pulse.Tick += Animate;
        audition.Tick += (_, _) =>
        {
            audition.Stop();
            if (capture is null && !closing)
                Play(Editor.Selected, rehearsal: true, quiet: true);
        };
        ready = true;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        ResizeWorkspace();
        await LoadDevicesAsync();
    }

    private void Select(Gesture pose)
    {
        audition.Stop();
        scene.Rehearsal = null;
        Editor.Select(pose, profile.Reactions[pose]);
        scene.SamplePose = pose;
        if (scene.Camera is null && scene.Photo is null)
            scene.Sample = Art.Sample(pose);
        Redraw();
    }

    private void Edit(object? sender, EventArgs e)
    {
        var pose = Editor.Selected;
        bool toggle = profile.Reactions[pose].Enabled != Editor.Current.Enabled;
        profile.Reactions[pose] = Editor.Current;
        pads[pose].SetAutomatic(Editor.Current.Enabled);
        scene.Rehearsal = null;
        if (scene.Fingers.Pose == pose)
            scene.TipStyle = Editor.Current.Enabled ? Editor.Current.Finger : FingerStyle.None;
        if (scene.Live?.Pose == pose && !Editor.Current.Enabled)
            scene.Live = null;
        audition.Stop();
        if (!toggle && capture is null)
            audition.Start();
        Changed();
        Redraw();
    }

    private void Rehearse(object? sender, EventArgs e) => Play(Editor.Selected, rehearsal: true);

    private void Play(Gesture pose, bool rehearsal = false, bool detected = false, bool quiet = false)
    {
        audition.Stop();
        var reaction = profile.Reactions[pose];
        if (detected && !reaction.Enabled)
            return;

        var fingers = scene.Camera is null && rehearsal
            ? scene.Photo is null ? Fingers.Sample(pose) : scene.PhotoTips
            : scene.Fingers;
        bool noAnchor = pose is Gesture.Middle or Gesture.DoubleMiddle && fingers.Pose != pose;
        bool stamp = !rehearsal && !detected && (scene.Camera is null || noAnchor);
        var cue = new Cue(pose, reaction, CameraSession.Now, stamp ? default : fingers, stamp);
        if (rehearsal)
        {
            scene.Rehearsal = cue;
            if (scene.Camera is not null && !scene.Fingers.Left.HasValue &&
                pose is Gesture.Middle or Gesture.DoubleMiddle && reaction.Finger != FingerStyle.None)
                Notify("指先の演出は中指を立てると表示されます");
        }
        else
        {
            scene.Live = cue;
            scene.Rehearsal = null;
        }
        if (!quiet && profile.Sound && (!rehearsal || output is null))
        {
            try
            {
                audio.Play(pose);
            }
            catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or IOException)
            {
                profile.Sound = false;
                ApplyPreferences();
                Changed();
                Notify("効果音を再生できないためオフにしました。");
            }
        }
        Redraw();
        pulse.Start();
    }

    private void Animate(object? sender, EventArgs e)
    {
        long now = CameraSession.Now;
        bool redraw = scene.Tick(now);
        if (capture is not null && video is null && cameraStop?.IsCancellationRequested != true &&
            now - openingSince > 2500)
            StatusDetail.Text = "映像を待っています。カメラの使用許可を求める通知がないか確認してください。";
        if (video is not null && now - lastFrame > 350)
        {
            if (scene.Camera is not null)
            {
                // Do not leave a frozen camera image on the program output during a stall.
                scene.Camera = null;
                ClearDetection();
                redraw = true;
            }
            if (now - lastFrame > 1500)
            {
                StatusDetail.Text = "映像の受信を待っています";
                Performance.Text = "";
            }
        }

        if (redraw)
        {
            Preview.InvalidateVisual();
            output?.RenderFrame();
        }
        if (!redraw && capture is null && scene.Live is null && scene.Rehearsal is null)
            pulse.Stop();
    }

    private void Redraw()
    {
        scene.Now = CameraSession.Now;
        Preview.InvalidateVisual();
        output?.RenderFrame();
    }

    private void Changed()
    {
        if (!saveAllowed)
            return;
        dirty = true;
        save.Stop();
        save.Start();
    }

    private void SaveChanges()
    {
        save.Stop();
        if (!dirty)
            return;
        try
        {
            store.Write(profile);
            dirty = false;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException)
        {
            Notify("設定を保存できませんでした。保存先の空き容量とアクセス権を確認してください。");
        }
    }

    private void ExportSticker(object? sender, EventArgs e)
    {
        var export = new ExportWindow(Editor.Selected, Editor.Current, scene.ReducedMotion, scene.Photo) { Owner = this };
        if (export.ShowDialog() == true)
            Notify(export.Composite.IsChecked == true ? "写真に演出を合成して保存しました" : "透過スタンプを保存しました");
    }

    private void Notify(string message)
    {
        NotificationText.Text = message;
        Notification.Visibility = Visibility.Visible;
        toast.Stop();
        toast.Start();
    }

    private void ToggleAudio(object sender, RoutedEventArgs e)
    {
        profile.Sound = !profile.Sound;
        if (!profile.Sound)
            audio.Stop();
        ApplyPreferences();
        Changed();
        Notify(profile.Sound ? "効果音をオンにしました" : "効果音をオフにしました");
    }

    private void ApplyPreferences()
    {
        AudioIcon.Kind = profile.Sound ? "Sound" : "Mute";
        AudioButton.ToolTip = profile.Sound ? "効果音をオフにする" : "効果音をオンにする";
        AutomationProperties.SetName(AudioButton, (string)AudioButton.ToolTip);
        scene.ReducedMotion = profile.ReducedMotion || !SystemParameters.ClientAreaAnimation;
        pulse.Interval = TimeSpan.FromMilliseconds(profile.Economy ? 66 : 33);
        if (capture is not null && capture.Options.Economy != profile.Economy)
            capture.Options = new(PauseButton.IsChecked == true, profile.Economy);
    }

    private void OnShortcut(object sender, KeyEventArgs e)
    {
        if (Devices.IsDropDownOpen || Editor.FingerBox.IsDropDownOpen)
            return;
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is Key.Enter or Key.O or Key.S)
        {
            if (!e.IsRepeat)
            {
                if (e.Key == Key.Enter)
                    Rehearse(this, e);
                else if (e.Key == Key.S)
                    ExportSticker(this, e);
                else if (MediaButton.IsEnabled)
                    ChooseMedia(this, e);
                else
                    Notify("カメラを停止してから写真や動画を選んでください");
            }
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape)
        {
            audition.Stop();
            if (Keyboard.FocusedElement is TextBoxBase)
                pads[Editor.Selected].Focus();
            else if (focus)
                SwitchFocus();
            else
            {
                scene.Live = scene.Rehearsal = null;
                audio.Stop();
                Notification.Visibility = Visibility.Collapsed;
                Redraw();
            }
            e.Handled = true;
            return;
        }
        if (Keyboard.Modifiers != ModifierKeys.None || Keyboard.FocusedElement is TextBoxBase)
            return;
        int index = e.Key switch
        {
            >= Key.D1 and <= Key.D6 => e.Key - Key.D1,
            >= Key.NumPad1 and <= Key.NumPad6 => e.Key - Key.NumPad1,
            _ => -1,
        };
        if (index >= 0)
        {
            if (!e.IsRepeat)
            {
                var pose = StudioProfile.Pads[index];
                pads[pose].IsChecked = true;
                Play(pose);
            }
            e.Handled = true;
            return;
        }

        if (e.IsRepeat)
            return;
        switch (e.Key)
        {
            case Key.F11:
                SwitchFocus();
                break;
            case Key.F1:
                ShowHelp(this, e);
                break;
            case Key.Space when Keyboard.FocusedElement is not ButtonBase and not ComboBox:
                Rehearse(this, e);
                break;
            case Key.P when PauseButton.Visibility == Visibility.Visible:
                PauseButton.IsChecked = !PauseButton.IsChecked;
                TogglePause(this, e);
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void PreviewClicked(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && !FocusButton.IsMouseOver && !PhotoClose.IsMouseOver && !FocusStop.IsMouseOver)
            SwitchFocus();
    }

    private void ToggleFocus(object sender, RoutedEventArgs e) => SwitchFocus();

    private void SwitchFocus()
    {
        focus = !focus;
        var visible = focus ? Visibility.Collapsed : Visibility.Visible;
        Header.Visibility = Footer.Visibility = Editor.Visibility = CameraTools.Visibility =
            Pads.Visibility = PadsLabel.Visibility = visible;
        FocusIcon.Kind = focus ? "Shrink" : "Expand";
        FocusButton.ToolTip = focus ? "通常表示に戻る（Esc）" : "プレビューを拡大（F11）";
        if (focus)
        {
            restoreState = WindowState;
            WindowState = WindowState.Maximized;
            FocusButton.Focus();
        }
        else
            WindowState = restoreState;
        ResizeWorkspace();
        UpdateCameraControls();
    }

    private void OnResize(object sender, SizeChangedEventArgs e)
    {
        if (ready)
            ResizeWorkspace();
    }

    private void ResizeWorkspace()
    {
        var fit = Math.Min(1, Math.Min(ActualWidth / 940, ActualHeight / 610));
        if (fit <= 0)
            return;
        Frame.LayoutTransform = fit < 1 ? new ScaleTransform(fit, fit) : Transform.Identity;
        compact = ActualHeight / fit < 770 || ActualWidth / fit < 1110;
        InspectorWidth.Width = new(focus ? 0 : compact ? 318 : 362);
        Workspace.Margin = focus ? new Thickness(12) : compact ? new(16, 12, 16, 12) : new(26, 23, 26, 23);
        CameraRow.Height = new(focus ? 0 : compact ? 53 : 60);
        PadsHeading.Height = new(focus ? 0 : compact ? 42 : 60);
        PadsRow.Height = new(focus ? 0 : compact ? 88 : 112);
        foreach (var pad in pads.Values)
            pad.Compact(compact);
        SizeDeck();
    }

    private void SizeDeck(object? sender = null, SizeChangedEventArgs? e = null)
    {
        double controls = CameraRow.Height.Value + PadsHeading.Height.Value + PadsRow.Height.Value;
        double w = Math.Min(Workspace.ActualWidth, Math.Max(550, (Workspace.ActualHeight - controls) * 16 / 9));
        Deck.Width = w;
        Deck.Height = Math.Min(Workspace.ActualHeight, w * 9 / 16 + controls);
    }

    private void OnStateChanged(object sender, EventArgs e)
    {
        Frame.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : default;
        MaximizeIcon.Kind = WindowState == WindowState.Maximized ? "Restore" : "Maximize";
    }

    private void Maximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void CloseStudio(object sender, RoutedEventArgs e) => Close();

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (closing)
        {
            e.Cancel = cameraRun is { IsCompleted: false };
            return;
        }
        closing = true;
        audition.Stop();
        lifetime.Cancel();
        output?.Close();
        audio.Dispose();
        pulse.Stop();
        SaveChanges();
        toast.Stop();
        lifetime.Dispose();
        if (cameraRun is { IsCompleted: false } running)
        {
            e.Cancel = true;
            StopCamera();
            await running;
            await Dispatcher.InvokeAsync(() =>
            {
                if (IsVisible)
                    Close();
            }, DispatcherPriority.Background);
        }
    }
}
