using System.Threading.Channels;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Party.Core;
using Party.Studio.Capture;
using Party.Studio.Controls;
using Party.Studio.Stage;

namespace Party.Studio;

internal partial class MainWindow
{
    private readonly HoldGate gate = new();
    private readonly FingerTracking tracking = new();
    private ICameraSession? capture;
    private CancellationTokenSource? cameraStop;
    private Task? cameraRun;
    private WriteableBitmap? video;
    private long lastFrame;
    private long fpsStart;
    private int frameCount;
    private double inferenceTime;
    private bool scanning;
    private long openingSince;

    private async void RefreshDevices(object sender, RoutedEventArgs e) => await LoadDevicesAsync();

    private async Task LoadDevicesAsync()
    {
        if (closing || scanning || capture is not null)
            return;
        scanning = true;
        UpdateCameraControls();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(6));
        try
        {
            string? id = (Devices.SelectedItem as CameraDevice)?.SourceId;
            var devices = await discover(timeout.Token);
            if (closing)
                return;
            Devices.ItemsSource = devices;
            Devices.SelectedIndex = devices.Length == 0 ? -1 : Math.Max(0, Array.FindIndex(devices, d => d.SourceId == id));
            EmptyDevice.Visibility = devices.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyDevice.Text = "カメラが見つかりません";
            if (scene.Photo is not null || loadingPhoto)
                return;
            if (devices.Length == 0)
                StatusDetail.Text = "カメラを接続して一覧を更新してください。数字キーでも再生できます。";
            else
                StatusDetail.Text = "カメラなしでも演出を試せます";
        }
        catch (Exception) when (!closing)
        {
            Devices.ItemsSource = null;
            EmptyDevice.Visibility = Visibility.Visible;
            EmptyDevice.Text = "一覧を取得できません";
            StatusDetail.Text = "Windows のカメラのアクセス許可を確認して、一覧を更新してください。";
        }
        catch (Exception) when (closing)
        {
            // Cancellation is expected while closing a window with device discovery in flight.
        }
        finally
        {
            scanning = false;
            UpdateCameraControls();
        }
    }

    private void ToggleCamera(object sender, RoutedEventArgs e)
    {
        if (cameraRun is { IsCompleted: false })
        {
            StopCamera();
            return;
        }
        if (Devices.SelectedItem is CameraDevice device && !scanning && !closing && !loadingPhoto)
            cameraRun = RunCameraAsync(device);
    }

    private async Task RunCameraAsync(CameraDevice device)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        cameraStop = stop;
        var session = createSession();
        session.Options = new(false, profile.Economy);
        capture = session;
        scene.Photo = null;
        scene.Sample ??= Art.Sample(Editor.Selected);
        audition.Stop();
        openingSince = CameraSession.Now;
        pulse.Start();
        string? issue = null;
        Status.Text = "接続中";
        StatusDetail.Text = "カメラを起動しています…";
        ClearDetection();
        scene.Live = scene.Rehearsal = null;
        UpdateCameraControls();
        Redraw();
        try
        {
            await session.RunAsync(device, frame => Dispatcher.InvokeAsync(() =>
            {
                if (!stop.IsCancellationRequested && !closing && CameraSession.Now - frame.CapturedAt <= 350)
                    Present(frame, session);
            }, DispatcherPriority.Render).Task, stop.Token);
        }
        catch (Exception) when (stop.IsCancellationRequested)
        {
            // The driver may report a cancellation as an HRESULT rather than TaskCanceledException.
        }
        catch (UnauthorizedAccessException)
        {
            issue = "Windows の設定で、デスクトップ アプリのカメラへのアクセスを許可してください。";
        }
        catch (Exception ex) when (ex is ChannelClosedException or TimeoutException or OperationCanceledException)
        {
            issue = video is null
                ? "映像が届きません。カメラの接続と使用許可の通知を確認し、再度開始してください。"
                : "映像の受信が止まりました。接続を確認し、カメラ一覧を更新してください。";
        }
        catch (Exception ex)
        {
            issue = $"カメラを開始できません。使用中のアプリを閉じて再試行してください（{ex.HResult:X8}）。";
        }
        finally
        {
            await Dispatcher.InvokeAsync(() =>
            {
                ClearVideo();
                cameraStop = null;
                capture = null;
                UpdateCameraControls();
                Status.Text = "カメラ オフ";
                StatusDetail.Text = issue ?? "カメラなしでも演出を試せます";
                if (issue is not null && !closing)
                    Notify(issue);
            });
        }
    }

    private void Present(CameraFrame frame, ICameraSession session)
    {
        if (video is null || video.PixelWidth != frame.Width || video.PixelHeight != frame.Height)
        {
            ClearDetection();
            video = new WriteableBitmap(frame.Width, frame.Height, 96, 96, PixelFormats.Bgr32, null);
            scene.Sample = null;
            scene.Rehearsal = null;
            frameCount = 0;
            fpsStart = frame.CapturedAt;
            inferenceTime = 0;
            Status.Text = "カメラ使用中";
            StatusDot.Fill = Art.Brush(0x16A877);
            UpdateCameraControls();
            pulse.Start();
        }
        scene.Camera = video;
        lastFrame = frame.CapturedAt;
        video.WritePixels(new Int32Rect(0, 0, frame.Width, frame.Height), frame.Pixels, frame.Width * 4, 0);
        if (!session.Options.Paused && ReferenceEquals(session.Options, frame.Options))
        {
            scene.Hands = frame.Hands;
            var viewport = new Viewport(frame.Width, frame.Height, scene.Mirror);
            tracking.Update(frame.Hands, viewport, lastFrame);
            scene.Fingers = tracking.Visible;
            var tipPose = scene.Fingers.Pose;
            scene.TipStyle = tipPose != Gesture.None && profile.Reactions[tipPose].Enabled
                ? profile.Reactions[tipPose].Finger : FingerStyle.None;
            if (!scene.ReducedMotion)
                scene.Trail.Record(scene.Fingers, scene.TipStyle, lastFrame);
            var observed = frame.Hands.Pose;
            bool enabled = observed != Gesture.None && profile.Reactions[observed].Enabled;
            var state = gate.Observe(enabled ? observed : Gesture.None, frame.CapturedAt, profile.HoldMs);
            foreach (var (pose, pad) in pads)
                pad.SetProgress(state.Pose == pose ? state.Progress : 0);
            StatusDetail.Text = observed == Gesture.None
                ? frame.Hands.Count == 0 ? "手全体をカメラに映してください" : "ジェスチャーを待っています"
                : enabled ? observed.Name() : $"{observed.Name()}（自動認識オフ）";
            if (state.Fired != Gesture.None)
                Play(state.Fired, detected: true);
        }

        frameCount++;
        inferenceTime += frame.InferenceMs;
        if (lastFrame - fpsStart > 1000)
        {
            Performance.Text = $"{frame.Width} × {frame.Height}    {frameCount * 1000d / (lastFrame - fpsStart):F0} fps" +
                (session.Options.Paused ? "" : $"    推論 {inferenceTime / frameCount:F1} ms");
            frameCount = 0;
            fpsStart = lastFrame;
            inferenceTime = 0;
        }
        Redraw();
    }

    private void StopCamera()
    {
        if (cameraStop is null)
            return;
        Status.Text = "停止中";
        StatusDetail.Text = "カメラを解放しています";
        cameraStop.Cancel();
        ClearVideo();
        UpdateCameraControls();
    }

    private void ClearVideo()
    {
        ClearDetection();
        scene.Live = scene.Rehearsal = null;
        scene.Camera = null;
        video = null;
        PauseButton.IsChecked = false;
        PauseIcon.Kind = "Pause";
        PauseButton.ToolTip = "認識を一時停止（P）";
        StatusDot.Fill = Art.Brush(0x9698A6);
        Performance.Text = "";
        if (!closing)
            scene.Sample ??= Art.Sample(Editor.Selected);
        Redraw();
    }

    private void ClearDetection()
    {
        tracking.Clear();
        gate.Reset();
        scene.ClearTracking();
        foreach (var pad in pads.Values)
            pad.SetProgress(0);
    }

    private void UpdateCameraControls()
    {
        bool busy = capture is not null;
        bool live = video is not null;
        bool stopping = cameraStop?.IsCancellationRequested == true;
        CameraButton.IsEnabled = !closing && !stopping && !scanning && !loadingPhoto && Devices.SelectedItem is CameraDevice;
        CameraLabel.Text = stopping ? "停止中…" : live ? "カメラを停止" : busy ? "キャンセル" : "カメラを開始";
        AutomationProperties.SetName(CameraButton, CameraLabel.Text);
        CameraIcon.Kind = busy ? "Stop" : "Camera";
        CameraButton.Background = (Brush)FindResource(busy ? "Danger" : "Purple");
        Reload.IsEnabled = Devices.IsEnabled = !busy && !scanning;
        PauseButton.Visibility = LiveIndicator.Visibility = live ? Visibility.Visible : Visibility.Collapsed;
        FocusStop.Visibility = focus && busy && !stopping ? Visibility.Visible : Visibility.Collapsed;
        SampleIcon.Visibility = live ? Visibility.Collapsed : Visibility.Visible;
        MediaButton.IsEnabled = !busy && !closing && !loadingPhoto;
        MediaLabel.Text = loadingPhoto ? "認識中…" : "写真・動画";
        PhotoClose.Visibility = scene.Photo is not null ? Visibility.Visible : Visibility.Collapsed;
        MirrorButton.IsEnabled = scene.Photo is null;
        FeedLabel.Text = live ? PauseButton.IsChecked == true ? "認識を一時停止中" : "カメラ" :
            scene.Photo is not null ? "写真・手元のみ" : "サンプル";
    }

    private void ChangeMirror(object sender, RoutedEventArgs e)
    {
        scene.Mirror = profile.Mirror = MirrorButton.IsChecked == true;
        ClearDetection();
        Redraw();
        Changed();
        if (video is null)
            Notify(scene.Mirror ? "カメラ映像を左右反転します" : "カメラ映像を元の向きで表示します");
    }

    private void ChangeSkeleton(object sender, RoutedEventArgs e)
    {
        scene.Skeleton = SkeletonButton.IsChecked == true;
        Redraw();
        if (video is null && scene.Photo is null && scene.Skeleton)
            Notify("カメラ開始後、手の骨格をプレビューだけに表示します");
    }

    private void TogglePause(object sender, RoutedEventArgs e)
    {
        if (capture is null)
            return;
        bool paused = PauseButton.IsChecked == true;
        capture.Options = new(paused, profile.Economy);
        ClearDetection();
        scene.Live = scene.Rehearsal = null;
        PauseIcon.Kind = paused ? "Play" : "Pause";
        PauseButton.ToolTip = paused ? "認識を再開（P）" : "認識を一時停止（P）";
        StatusDetail.Text = paused ? "認識を一時停止中" : "ジェスチャーを待っています";
        UpdateCameraControls();
        Redraw();
    }
}
