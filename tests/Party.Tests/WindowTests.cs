using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Party.Core;
using Party.Studio;
using Party.Studio.Capture;
using Party.Studio.Controls;
using Party.Studio.Stage;
using Party.Vision;

namespace Party.Tests;

[TestClass]
public sealed class WindowTests
{
    private static void Idle()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => frame.Continue = false);
        Dispatcher.PushFrame(frame);
    }

    private static void Take(FrameworkElement element, string name)
    {
        var folder = Environment.GetEnvironmentVariable("MFD_RENDER_DIR");
        if (folder is null)
            return;
        Directory.CreateDirectory(folder);
        var image = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth),
            (int)Math.Ceiling(element.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        var drawing = new DrawingVisual();
        using (var dc = drawing.RenderOpen())
        {
            dc.DrawRectangle(new VisualBrush(element), null, new Rect(element.RenderSize));
        }
        image.Render(drawing);
        StageTests.Save(image, Path.Combine(folder, name + ".png"));
    }

    private static void Offscreen(Window window)
    {
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -12000;
        window.Top = -12000;
        window.Show();
        Idle();
    }

    [STATestMethod]
    public void StudioLayoutsAndEditing()
    {
        var dir = Directory.CreateTempSubdirectory();
        var store = new ProfileStore(Path.Combine(dir.FullName, "studio.json"));
        var window = new MainWindow(store, _ => Task.FromResult<CameraDevice[]>([new("USB Camera", null!, "demo")]));
        try
        {
            Offscreen(window);
            Assert.IsNull(window.Preview.Scene?.Camera);
            Assert.AreEqual(6, window.Pads.Children.Count);
            Assert.AreEqual(Gesture.Middle, window.Editor.Selected);
            Assert.IsNotNull(window.Preview.Scene?.Sample);
            foreach (var (w, h) in new[] { (1240, 844), (1090, 725), (960, 620), (800, 500), (1536, 835),
                (1280, 788), (1100, 715), (1120, 800), (1024, 768), (1366, 700) })
            {
                window.Width = w;
                window.Height = h;
                Idle();
                TestContext.WriteLine($"{w}x{h} actual={window.RenderSize} deck={window.Deck.RenderSize} tools={window.CameraTools.RenderSize} " +
                    $"scroll={window.Editor.InspectorScroll.ScrollableHeight}");
                Assert.IsGreaterThan(500d, window.PreviewBox.ActualWidth);
                Assert.IsGreaterThan(200d, window.PreviewBox.ActualHeight);
                Assert.IsGreaterThan(135d, window.Devices.ActualWidth);
                Assert.IsGreaterThan(95d, window.CameraButton.ActualWidth);
                Assert.IsGreaterThan(70d, window.Pads.Children.Cast<GesturePad>().Min(pad => pad.ActualWidth));
                Assert.AreEqual(0d, window.Editor.InspectorScroll.ScrollableHeight, $"Editor overflow at {w}×{h}");
                Take(window.Frame, $"Studio-{w}");
            }
            var pad = (GesturePad)window.Pads.Children[1];
            pad.IsChecked = true;
            window.Editor.Caption.Text = "ダブル！";
            window.Editor.FingerBox.SelectedIndex = 2;
            window.Editor.Duration.Value = 4;
            Assert.AreEqual(Gesture.DoubleMiddle, window.Editor.Selected);
            Assert.AreEqual("ダブル！", window.Editor.Current.Caption);
            Assert.AreEqual(FingerStyle.Tape, window.Editor.Current.Finger);
            var peer = new ButtonAutomationPeer(window.Editor.TryButton);
            ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)!).Invoke();
            Idle();
            Assert.IsNotNull(window.Preview.Scene.Rehearsal);
            Assert.IsNull(window.Preview.Scene.Live);
            Take(window.Frame, "Studio-edited");
            ((GesturePad)window.Pads.Children[0]).IsChecked = true;
            Assert.IsNull(window.Preview.Scene.Rehearsal);
            Assert.AreEqual("F**K!", window.Editor.Caption.Text);
        }
        finally
        {
            window.Close();
            Idle();
        }
        Assert.AreEqual("ダブル！", store.Read().Reactions[Gesture.DoubleMiddle].Caption);
        File.Delete(Path.Combine(dir.FullName, "studio.json"));
        dir.Delete();
    }

    public required TestContext TestContext { get; set; }

    [STATestMethod]
    public void KeyboardCanPerformAndDismissEveryPadWithoutACamera()
    {
        var dir = Directory.CreateTempSubdirectory();
        var window = new MainWindow(new ProfileStore(Path.Combine(dir.FullName, "studio.json")),
            _ => Task.FromResult(Array.Empty<CameraDevice>()));
        try
        {
            Offscreen(window);
            var scene = window.Preview.Scene!;
            void Press(Key key)
            {
                var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), 0, key)
                {
                    RoutedEvent = Keyboard.PreviewKeyDownEvent,
                };
                window.RaiseEvent(e);
                Assert.IsTrue(e.Handled);
            }
            for (int i = 0; i < StudioProfile.Pads.Count; i++)
            {
                Press(Key.D1 + i);
                Assert.AreEqual(StudioProfile.Pads[i], window.Editor.Selected);
                Assert.AreEqual(StudioProfile.Pads[i], scene.Live?.Pose);
                Assert.IsNull(scene.Rehearsal);
                Press(Key.Escape);
                Assert.IsNull(scene.Live);
                Press(Key.NumPad1 + i);
                Assert.AreEqual(StudioProfile.Pads[i], scene.Live?.Pose);
            }
        }
        finally
        {
            window.Close();
            dir.Delete();
        }
    }

    [STATestMethod]
    public void CameraFailuresPermitRetryAndOtherInputs()
    {
        var dir = Directory.CreateTempSubdirectory();
        var failures = new Queue<Exception>([new UnauthorizedAccessException(), new TimeoutException(), new IOException()]);
        var window = new MainWindow(new ProfileStore(Path.Combine(dir.FullName, "studio.json")),
            _ => Task.FromResult<CameraDevice[]>([new("Replay", null!, "demo")]), () => new BrokenSession(failures.Dequeue()));
        try
        {
            Offscreen(window);
            foreach (string message in new[] { "アクセス", "映像が届きません", "開始できません" })
            {
                window.CameraButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                WaitUntil(() => window.CameraLabel.Text == "カメラを開始");
                Assert.IsTrue(window.CameraButton.IsEnabled);
                Assert.IsTrue(window.MediaButton.IsEnabled);
                Assert.IsNotNull(window.Preview.Scene!.Sample);
                Assert.IsNull(window.Preview.Scene.Camera);
                Assert.Contains(message, window.StatusDetail.Text);
            }
        }
        finally
        {
            window.Close();
            dir.Delete();
        }
    }

    private sealed class BrokenSession(Exception failure) : ICameraSession
    {
        public CaptureOptions Options { get; set; } = new(false, false);

        public Task RunAsync(CameraDevice device, Func<CameraFrame, Task> present, CancellationToken cancellationToken) =>
            Task.FromException(failure);
    }

    [STATestMethod]
    public void ClosingDuringStartupOrVideoDropsLateFramesAndReleasesTheWindow()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            foreach (bool live in new[] { false, true })
            {
                var session = new ReplaySession();
                var window = new MainWindow(new ProfileStore(Path.Combine(folder.FullName, "studio.json")),
                    _ => Task.FromResult<CameraDevice[]>([new("Replay", null!, "demo")]), () => session);
                Offscreen(window);
                window.CameraButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var scene = window.Preview.Scene!;
                Assert.AreEqual("キャンセル", window.CameraLabel.Text);
                var pixels = new byte[Fixtures.Size * Fixtures.Size * 4];
                if (live)
                {
                    var frame = session.Submit(pixels, default, Fixtures.Size);
                    WaitUntil(() => frame.IsCompletedSuccessfully);
                    Assert.IsNotNull(scene.Camera);
                    WaitUntil(() => scene.Camera is null);
                    StageTests.AssertSolid(scene, DisplayMode.Camera, 0xFF000000);
                    frame = session.Submit(pixels, default, Fixtures.Size);
                    WaitUntil(() => frame.IsCompletedSuccessfully);
                    Assert.IsNotNull(scene.Camera);
                }
                var late = session.Submit(pixels, default, Fixtures.Size);
                window.Close();
                Assert.IsNull(scene.Camera);
                WaitUntil(() => late.IsCompletedSuccessfully && !window.IsLoaded);
                Assert.IsNull(scene.Camera);
                Assert.IsNull(scene.Live);
                Assert.IsNull(scene.Fingers.Left);
            }
        }
        finally
        {
            folder.Delete();
        }
    }

    [STATestMethod]
    public void LoadsPhotoAsAPrivatePreviewWithNoCamera()
    {
        var dir = Directory.CreateTempSubdirectory();
        var window = new MainWindow(new ProfileStore(Path.Combine(dir.FullName, "studio.json")),
            _ => Task.FromResult(Array.Empty<CameraDevice>()));
        try
        {
            Offscreen(window);
            Assert.IsFalse(window.CameraButton.IsEnabled);
            Assert.IsTrue(window.MediaButton.IsEnabled);
            var scene = window.Preview.Scene!;
            foreach (var (file, pose) in new[] { ("victory", Gesture.Peace), ("middle_palm", Gesture.Middle) })
            {
                var job = window.Dispatcher.InvokeAsync(() => window.LoadMediaAsync(
                    Path.Combine(AppContext.BaseDirectory, "fixtures", file + ".jpg"))).Task.Unwrap();
                WaitUntil(() => job.IsCompleted);
                Assert.IsTrue(job.IsCompletedSuccessfully);
                Assert.AreEqual(pose, scene.Photo?.Pose);
                Assert.AreEqual(pose, scene.Rehearsal?.Pose);
                Assert.AreEqual(pose, window.Editor.Selected);
                Assert.IsNull(scene.Live);
                Assert.IsNull(scene.Camera);
                Assert.IsNull(scene.Sample);
                Assert.IsFalse(window.MirrorButton.IsEnabled);
                Assert.IsTrue(window.PhotoClose.IsVisible);
                StageTests.AssertSolid(scene, Party.Studio.Stage.DisplayMode.Camera, 0xFF000000);
                StageTests.AssertSolid(scene, Party.Studio.Stage.DisplayMode.Green, 0xFF00FF00);
                if (pose == Gesture.Middle)
                    VerifyPhotoExport(scene.Photo!);
            }
            window.PhotoClose.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.IsNull(scene.Photo);
            Assert.IsNotNull(scene.Sample);
            Assert.IsTrue(window.MirrorButton.IsEnabled);
        }
        finally
        {
            window.Close();
            dir.Delete();
        }
    }

    private static void VerifyPhotoExport(Photo photo)
    {
        var dialog = new ExportWindow(photo.Pose, Reaction.Default(photo.Pose), false, photo);
        try
        {
            Offscreen(dialog);
            Assert.IsTrue(dialog.Composite.IsVisible);
            Assert.IsNull(dialog.Design.Backdrop);
            Assert.IsNull(dialog.Design.Anchors.Left);
            Assert.IsTrue(dialog.Design.IncludeHand);
            Assert.IsFalse(dialog.Adjust.IsVisible);
            dialog.Position.Value = 480;
            Assert.AreEqual(480, dialog.Preview.Scene?.Now);
            dialog.Overlay.IsChecked = true;
            Assert.AreEqual(DisplayMode.Transparent, dialog.Preview.Mode);
            Assert.IsNull(dialog.Design.Backdrop);
            Assert.IsNotNull(dialog.Design.Anchors.Left);
            Assert.IsFalse(dialog.Design.IncludeHand);
            Assert.IsTrue(dialog.Adjust.IsVisible);
            Assert.AreEqual(480, dialog.Design.PosterMs);
            Idle();
            Take((FrameworkElement)dialog.Content, "Dialog-Overlay");
            dialog.Composite.IsChecked = true;
            Assert.AreEqual(DisplayMode.Studio, dialog.Preview.Mode);
            Assert.AreSame(photo, dialog.Design.Backdrop);
            Assert.IsFalse(dialog.Design.IncludeHand);
            Assert.IsNotNull(dialog.Design.Anchors.Left);
            Assert.IsNull(dialog.Preview.Scene?.Camera);
            Idle();
            Take((FrameworkElement)dialog.Content, "Dialog-Photo");
            dialog.IncludeHand.IsChecked = true;
            Assert.IsNull(dialog.Preview.Scene?.Photo);
            Assert.IsNull(dialog.Design.Anchors.Left);
            Assert.AreEqual(DisplayMode.Transparent, dialog.Preview.Mode);
        }
        finally
        {
            dialog.Close();
        }
    }

    [STATestMethod]
    public void PlaceTwoFingertipsOnAnUnrecognizedPhotoAndKeepTheOverlayPrivate()
    {
        var pose = Gesture.DoubleMiddle;
        var sample = Fingers.Sample(pose);
        var photo = new Photo(Art.Sample(pose), default, Gesture.None);
        var dialog = new ExportWindow(pose, Reaction.Default(pose), false, photo);
        try
        {
            Offscreen(dialog);
            dialog.Overlay.IsChecked = true;
            Assert.IsTrue(dialog.Adjust.IsVisible);
            Assert.Contains("仮の位置", dialog.Privacy.Text);
            var initial = dialog.Design.Anchors;
            Assert.AreEqual(Gesture.DoubleMiddle, initial.Pose);
            void Edit(bool accept)
            {
                dialog.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
                {
                    var editor = dialog.OwnedWindows.OfType<AnchorWindow>().Single();
                    try
                    {
                        if (!accept)
                        {
                            editor.Reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            Assert.AreEqual(initial, editor.Result);
                            editor.Close();
                            return;
                        }
                        Assert.AreSame(photo, editor.Preview.Scene!.Photo);
                        Assert.AreEqual(4, editor.Choices.Children.Count);
                        editor.Pick(initial.Right!.Value.Tip);
                        Assert.AreEqual(2, editor.Guide.SelectedIndex);
                        editor.Place(new Point(-20, 750));
                        Assert.AreEqual(new Point(0, 720), editor.Result.Right!.Value.Tip);
                        var points = new[] { sample.Left!.Value.Tip, sample.Left.Value.Base,
                            sample.Right!.Value.Tip, sample.Right.Value.Base };
                        for (int i = 0; i < points.Length; i++)
                        {
                            ((RadioButton)editor.Choices.Children[i]).IsChecked = true;
                            editor.Place(points[i]);
                        }
                        foreach (var key in new[] { Key.D1, Key.Right, Key.Left })
                        {
                            var press = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(editor), 0, key)
                            {
                                RoutedEvent = Keyboard.PreviewKeyDownEvent,
                            };
                            editor.RaiseEvent(press);
                            Assert.IsTrue(press.Handled);
                            if (key == Key.Right)
                                Assert.AreEqual(points[0].X + 1, editor.Result.Left!.Value.Tip.X);
                        }
                        Assert.AreEqual(sample, editor.Result);
                        Idle();
                        Take((FrameworkElement)editor.Content, "Dialog-Align");
                        editor.Width = 632;
                        editor.Height = 430;
                        Idle();
                        Assert.IsGreaterThan(110d, editor.Preview.TranslatePoint(new Point(0, 720), editor).Y -
                            editor.Preview.TranslatePoint(new Point(), editor).Y);
                        Take((FrameworkElement)editor.Content, "Dialog-AlignCompact");
                        editor.Apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }
                    finally
                    {
                        if (editor.IsVisible)
                            editor.Close();
                    }
                });
                dialog.Adjust.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            Edit(true);
            Assert.AreEqual(sample, dialog.Design.Anchors);
            Assert.IsNull(dialog.Design.Backdrop);
            Assert.IsNull(dialog.Preview.Scene!.Photo);
            Assert.DoesNotContain("仮の位置", dialog.Privacy.Text);
            Edit(false);
            Assert.AreEqual(sample, dialog.Design.Anchors);
            dialog.Composite.IsChecked = true;
            Assert.AreEqual(sample, dialog.Preview.Scene!.Fingers);
            Assert.AreSame(photo, dialog.Design.Backdrop);
            dialog.IncludeHand.IsChecked = true;
            Assert.IsFalse(dialog.Adjust.IsVisible);
            Assert.IsNull(dialog.Design.Backdrop);
            Assert.IsNull(dialog.Design.Anchors.Left);
        }
        finally
        {
            dialog.Close();
        }
    }

    [STATestMethod]
    public void MiddleUpgradesToDoubleAndStopsCleanly()
    {
        var dir = Directory.CreateTempSubdirectory();
        var session = new ReplaySession();
        var window = new MainWindow(new ProfileStore(Path.Combine(dir.FullName, "studio.json")),
            _ => Task.FromResult<CameraDevice[]>([new("Replay", null!, "demo")]), () => session);
        using var tracker = new HandTracker();
        const int width = 960;
        var image = Fixtures.Load("middle_back");
        var single = Fixtures.Draw(image, width: width);
        var pair = Fixtures.Draw(image, width: width, pair: true);
        try
        {
            Offscreen(window);
            window.CameraButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.IsFalse(window.MediaButton.IsEnabled);
            var scene = window.Preview.Scene!;
            void Submit(byte[] pixels, int count)
            {
                for (int i = 0; i < count; ++i)
                {
                    var hands = tracker.Process(pixels, width, Fixtures.Size);
                    var task = session.Submit(pixels, hands, width);
                    WaitUntil(() => task.IsCompleted);
                    Assert.IsTrue(task.IsCompletedSuccessfully);
                }
            }

            Submit(single, 10);
            Assert.IsNotNull(scene.Live);
            Assert.AreEqual(Gesture.Middle, scene.Live.Pose);
            Assert.IsFalse(scene.Live.HasStamp);
            Assert.AreEqual(FingerStyle.Fire, scene.TipStyle);
            Assert.IsNull(scene.Sample);
            Assert.IsTrue(window.PauseButton.IsVisible);
            Assert.IsNotNull(scene.Camera);
            Submit(pair, 12);
            Assert.AreEqual(Gesture.DoubleMiddle, scene.Live?.Pose);
            Assert.AreEqual(FingerStyle.Lightning, scene.TipStyle);
            Assert.IsTrue(scene.Fingers.Left?.Tip.X < scene.Fingers.Right?.Tip.X);
            var live = scene.Live;
            Submit(pair, 5);
            Assert.AreSame(live, scene.Live);
            window.Editor.TryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.AreSame(live, scene.Live);
            Assert.AreEqual(Gesture.Middle, scene.Rehearsal?.Pose);
            window.PauseButton.IsChecked = true;
            window.PauseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.IsTrue(session.Options.Paused);
            Submit(pair, 1);
            Assert.IsNotNull(scene.Camera);
            Assert.IsNull(scene.Live);
            Assert.IsNull(scene.Rehearsal);
            Assert.IsNull(scene.Fingers.Left);
            Assert.AreEqual(0, scene.Hands.Count);
            StageTests.AssertSolid(scene, DisplayMode.Blue, 0xFF0000FF);
            var key = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), 0, Key.D2)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent,
            };
            window.RaiseEvent(key);
            Assert.IsTrue(scene.Live?.HasStamp);
            window.CameraButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitUntil(() => window.CameraLabel.Text == "カメラを開始");
            Assert.IsNull(scene.Camera);
            Assert.IsNotNull(scene.Sample);
            Assert.IsTrue(window.MediaButton.IsEnabled);
        }
        finally
        {
            window.Close();
            WaitUntil(() => !window.IsLoaded);
            dir.Delete();
        }
    }

    private sealed class ReplaySession : ICameraSession
    {
        private Func<CameraFrame, Task>? present;
        private long? at;
        public CaptureOptions Options { get; set; } = new(false, false);

        public Task RunAsync(CameraDevice device, Func<CameraFrame, Task> present, CancellationToken cancellationToken)
        {
            this.present = present;
            return Task.Delay(Timeout.Infinite, cancellationToken);
        }

        public Task Submit(byte[] pixels, HandFrame hands, int width)
        {
            at = Math.Max(CameraSession.Now, (at ?? 0) + 55);
            return present!(new CameraFrame(pixels, width, Fixtures.Size, at.Value, hands, 3.5, Options));
        }
    }

    [STATestMethod]
    [TestCategory("Hardware")]
    public void WindowCanDisplayAndReleaseTheCamera()
    {
        string? name = Environment.GetEnvironmentVariable("MFD_CAMERA_TEST_DEVICE");
        if (string.IsNullOrWhiteSpace(name))
        {
            Assert.Inconclusive("MFD_CAMERA_TEST_DEVICE was not supplied.");
            return;
        }
        var dir = Directory.CreateTempSubdirectory();
        var window = new MainWindow(new ProfileStore(Path.Combine(dir.FullName, "studio.json")));
        try
        {
            Offscreen(window);
            WaitUntil(() => window.Devices.IsEnabled);
            var devices = window.Devices.Items.Cast<CameraDevice>().ToArray();
            TestContext.WriteLine($"total={devices.Length} matches={devices.Count(d => d.Name == name)}");
            window.Devices.SelectedItem = devices.First(d => d.Name == name);
            window.CameraButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitUntil(() => window.Preview.Scene!.Camera is not null || window.Status.Text == "カメラ オフ");
            TestContext.WriteLine(window.StatusDetail.Text);
            Assert.IsNotNull(window.Preview.Scene!.Camera);
            WaitUntil(() => window.Performance.Text.Contains("推論", StringComparison.Ordinal));
            TestContext.WriteLine(window.Performance.Text);
            window.CameraButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitUntil(() => window.Status.Text == "カメラ オフ", () => $"{window.Status.Text} {window.StatusDetail.Text}");
            Assert.IsNull(window.Preview.Scene!.Camera);
        }
        finally
        {
            window.Close();
            WaitUntil(() => !window.IsLoaded);
            dir.Delete();
        }
    }

    private static void WaitUntil(Func<bool> check, Func<string>? reason = null, int seconds = 25)
    {
        var timer = Stopwatch.StartNew();
        while (!check())
        {
            if (timer.Elapsed.TotalSeconds > seconds)
                Assert.Fail("Window did not reach the requested state. " + reason?.Invoke());
            Idle();
            Thread.Sleep(15);
        }
    }

    [STATestMethod]
    [TestCategory("Media")]
    public void SelectRangeAnalyzeSeekAndSaveMovie()
    {
        var folder = Directory.CreateTempSubdirectory();
        string path = Path.Combine(folder.FullName, "選択.mp4");
        string saved = Path.Combine(folder.FullName, "演出.mp4");
        var input = ClipExport.SaveAsync(ClipTests.Input(), path, false, new Progress<int>(), TestContext.CancellationToken);
        WaitUntil(() => input.IsCompleted, seconds: 75);
        input.GetAwaiter().GetResult();
        string? chosenFormat = null;
        var window = new ClipWindow(path, new StudioProfile(), false, picker =>
        {
            chosenFormat = picker.DefaultExt;
            picker.FileName = saved;
            return true;
        });
        try
        {
            Offscreen(window);
            WaitUntil(() => window.Analyze.IsEnabled, () => window.Status.Text);
            Assert.AreEqual(2, window.Length.Items.Count);
            window.Length.SelectedIndex = 0;
            Assert.IsTrue(window.Start.IsEnabled);
            window.Start.Value = 0.3;
            Idle();
            Assert.Contains("00:00.3", window.StartLabel.Text);
            window.Length.SelectedIndex = 1;
            Idle();
            Take((FrameworkElement)window.Content, "Dialog-Clip-Source");
            window.Analyze.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitUntil(() => window.Playback.IsVisible || window.Status.Text.Contains("できません", StringComparison.Ordinal),
                () => window.Status.Text, 75);
            Assert.IsTrue(window.Playback.IsVisible, window.Status.Text);
            Assert.Contains("2 回", window.Status.Text);
            Assert.AreEqual(0, window.Format.SelectedIndex);
            window.Position.Value = 44;
            Assert.AreEqual("両手の中指", window.Badge.Text);
            Assert.AreEqual("Play", window.PlayIcon.Kind);
            Assert.IsTrue(window.Save.IsEnabled);
            window.Position.Value = 20;
            Assert.AreEqual("中指", window.Badge.Text);
            window.Position.Value = 44;
            window.Format.SelectedIndex = 1;
            Assert.Contains("映像と演出", window.Hint.Text);
            Idle();
            Take((FrameworkElement)window.Content, "Dialog-Clip-Result");
            window.Save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitUntil(() => window.Actions.IsVisible && window.Status.Text.Contains("保存", StringComparison.Ordinal),
                () => window.Status.Text, 75);
            Assert.Contains("保存しました", window.Status.Text);
            Assert.AreEqual("mp4", chosenFormat);
            Assert.IsGreaterThan(100L, new FileInfo(saved).Length);
        }
        finally
        {
            window.Close();
            WaitUntil(() => !window.IsLoaded);
            File.Delete(saved);
            File.Delete(path);
            folder.Delete();
        }
    }

    [STATestMethod]
    public void InvalidClipReturnsToStudio()
    {
        var window = new ClipWindow(Path.Combine(AppContext.BaseDirectory, "fixtures", "middle_back.jpg"),
            new StudioProfile(), false);
        Offscreen(window);
        WaitUntil(() => window.Cancel.Content as string == "閉じる", () => window.Status.Text);
        Assert.IsFalse(window.Analyze.IsEnabled);
        Assert.Contains("MP4 を開けません", window.Status.Text);
        window.Cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        WaitUntil(() => !window.IsLoaded);
    }

    [STATestMethod]
    public void SaveDialogRejectsOriginalPathThenCompletesAPhotoExport()
    {
        var dir = Directory.CreateTempSubdirectory();
        var path = Path.Combine(dir.FullName, "写真 1.png");
        var result = Path.Combine(dir.FullName, "演出 出力.png");
        StageTests.Save(Fixtures.Load("middle_back"), path);
        var original = File.ReadAllBytes(path);
        var read = Task.Run(() => Photo.ReadAsync(path, TestContext.CancellationToken), TestContext.CancellationToken);
        WaitUntil(() => read.IsCompleted);
        var photo = read.GetAwaiter().GetResult();
        int requests = 0;
        var dialog = new ExportWindow(photo.Pose, Reaction.Default(photo.Pose), false, photo, picker =>
        {
            Assert.IsTrue(picker.OverwritePrompt);
            Assert.IsFalse(picker.AddToRecent);
            picker.FileName = ++requests == 1 ? path : result;
            return true;
        })
        {
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -12000,
            Top = -12000,
        };
        try
        {
            dialog.ContentRendered += (_, _) =>
            {
                dialog.Composite.IsChecked = true;
                dialog.Save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.IsTrue(dialog.Issue.IsVisible);
                Assert.Contains("元の写真", dialog.Issue.Text);
                dialog.Save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.IsFalse(dialog.Options.IsEnabled);
            };
            var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(25) };
            timeout.Tick += (_, _) => dialog.Close();
            timeout.Start();
            Assert.IsTrue(dialog.ShowDialog());
            timeout.Stop();
            Assert.AreEqual(2, requests);
            Assert.IsTrue(original.AsSpan().SequenceEqual(File.ReadAllBytes(path)));
            using var file = File.OpenRead(result);
            var saved = new PngBitmapDecoder(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            Assert.AreEqual(1920, saved.Frames[0].PixelWidth);
            Assert.AreEqual(1080, saved.Frames[0].PixelHeight);
        }
        finally
        {
            File.Delete(path);
            File.Delete(result);
            dir.Delete();
        }
    }

    [STATestMethod]
    public void ExportPreview()
    {
        var window = new ExportWindow(Gesture.DoubleMiddle, Reaction.Default(Gesture.DoubleMiddle), false);
        try
        {
            Offscreen(window);
            Assert.IsTrue(window.Still.IsChecked);
            Assert.IsTrue(window.Preview.Scene!.Live!.HasStamp);
            Assert.IsNull(window.Preview.Scene.Camera);
            Take((FrameworkElement)window.Content, "Dialog-Stamp");
            window.Motion.IsChecked = true;
            Idle();
            Assert.Contains("ループ", window.Hint.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [STATestMethod]
    public void DialogLayouts()
    {
        foreach (var page in Enum.GetValues<DialogPage>())
        {
            var window = new PanelDialog(page, new());
            try
            {
                Offscreen(window);
                Assert.IsGreaterThan(200d, window.ActualHeight);
                Take((FrameworkElement)window.Content, $"Dialog-{page}");
            }
            finally
            {
                window.Close();
            }
        }
    }
}
