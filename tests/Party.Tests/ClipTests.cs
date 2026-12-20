using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Party.Core;
using Party.Studio.Capture;
using Party.Studio.Stage;

namespace Party.Tests;

[TestClass]
public sealed class ClipTests
{
    public required TestContext TestContext { get; set; }

    private static BitmapSource Picture(bool pair)
    {
        const int width = ClipSequence.Width;
        const int height = ClipSequence.Height;
        var pixels = Fixtures.Draw(Fixtures.Load("middle_back"), width: width, height: height, pair: pair, scale: 0.65);
        // A red patch at the top and a blue patch at the bottom catch row-order and color-space errors.
        for (int y = 0; y < 60; y++)
            for (int x = 0; x < 60; x++)
            {
                pixels[(width * y + x) * 4 + 2] = 255;
                pixels[(width * (height - 1 - y) + x) * 4] = 255;
            }
        var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
        image.Freeze();
        return image;
    }

    internal static ClipSequence Input()
    {
        var single = Picture(false);
        var pair = Picture(true);
        var raw = new ClipSequence(new StudioProfile());
        for (int i = 0; i < 2 * ClipSequence.FrameRate; i++)
            raw.Append(i < ClipSequence.FrameRate ? single : pair, default);
        return raw;
    }

    [STATestMethod]
    public void SeekingReusesTheSurfaceAndUpdatesThePortraitMatteWithoutChangingAnotherViewer()
    {
        static BitmapSource Solid(int color)
        {
            var pixels = Enumerable.Repeat(color, 48 * 64).ToArray();
            var image = BitmapSource.Create(48, 64, 96, 96, PixelFormats.Bgr32, null, pixels, 48 * 4);
            image.Freeze();
            return image;
        }

        var clip = new ClipSequence(new StudioProfile());
        clip.Append(Solid(0xFF0000), default);
        clip.Append(Solid(0x0000FF), default);
        var player = new ClipBuffer();
        var encoder = new ClipBuffer();
        var canvas = new RenderTargetBitmap(320, 180, 24, 24, PixelFormats.Pbgra32);
        void Check(StageScene scene, bool red)
        {
            ExportWorker.Render(canvas, scene, DisplayMode.Studio);
            var pixel = new byte[4];
            // First read the matte in the side margin, then the frame itself.
            foreach (int x in new[] { 20, 160 })
            {
                canvas.CopyPixels(new Int32Rect(x, 90, 1, 1), pixel, 4, 0);
                Assert.IsGreaterThan(90, red ? pixel[2] - pixel[0] : pixel[0] - pixel[2]);
            }
        }

        var initial = clip.At(0, player);
        var independent = clip.At(0, encoder);
        Check(initial, true);
        var next = clip.At(1, player);
        Assert.AreSame(initial.Photo, next.Photo);
        Assert.AreNotSame(next.Photo, independent.Photo);
        Check(next, false);
        Check(independent, true);
        Check(clip.At(0, player), true);
        Assert.IsNull(clip.At(0, null).Photo);
    }

    [TestMethod]
    public async Task RejectsNonVideoAndOversizeBeforeDecoding()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "This is not an MP4 file.");
            await Assert.ThrowsExactlyAsync<InvalidDataException>(() => ClipSource.OpenAsync(path, TestContext.CancellationToken));
            using (var file = File.OpenWrite(path))
                file.SetLength(512L * 1024 * 1024 + 1);
            await Assert.ThrowsExactlyAsync<InvalidDataException>(() => ClipSource.OpenAsync(path, TestContext.CancellationToken));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [STATestMethod]
    [TestCategory("Media")]
    public async Task NativePortraitAndRotationMetadataGiveTheSameUprightFrame()
    {
        foreach (string name in new[] { "portrait.mp4", "rotation.mp4" })
        {
            var path = Path.Combine(AppContext.BaseDirectory, "fixtures", name);
            var clip = await ClipSource.OpenAsync(path, TestContext.CancellationToken);
            var frame = await clip.PreviewAsync(TimeSpan.FromSeconds(0.5), TestContext.CancellationToken);
            Assert.AreEqual(304, frame.Image.PixelWidth);
            Assert.AreEqual(540, frame.Image.PixelHeight);
            var color = new byte[4];
            frame.Image.CopyPixels(new Int32Rect(10, 10, 1, 1), color, 4, 0);
            Assert.IsTrue(color[0] < 20 && color[1] > 235 && color[2] > 235);
            frame.Image.CopyPixels(new Int32Rect(140, 70, 1, 1), color, 4, 0);
            Assert.IsTrue(color[0] < 20 && color[1] < 20 && color[2] > 235);
            frame.Image.CopyPixels(new Int32Rect(140, 440, 1, 1), color, 4, 0);
            Assert.IsTrue(color[0] < 20 && color[1] > 100 && color[2] < 20);
            Assert.IsNotNull(frame.Matte);
            var take = await clip.AnalyzeAsync(TimeSpan.FromSeconds(1.5), 24, new StudioProfile(), new Progress<int>(),
                TestContext.CancellationToken);
            Assert.AreEqual(0, take.Events);
            Assert.IsFalse(take.HasEffects);
            var buffer = new ClipBuffer();
            var first = take.At(0, buffer).Photo;
            Assert.IsNotNull(first?.Matte);
            Assert.AreSame(first, take.At(23, buffer).Photo);
            first.Image.CopyPixels(new Int32Rect(140, 70, 1, 1), color, 4, 0);
            Assert.IsTrue(color[0] < 20 && color[1] < 20 && color[2] > 235);
            await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => clip.AnalyzeAsync(TimeSpan.FromSeconds(2.5),
                24, new StudioProfile(), new Progress<int>(), TestContext.CancellationToken));
        }
    }

    [STATestMethod]
    [TestCategory("Media")]
    public async Task CancellingVideoExportDoesNotReplaceTheLastGoodFile()
    {
        var path = Path.GetTempFileName();
        try
        {
            var take = Input();
            foreach (bool transparent in new[] { false, true })
            {
                using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
                stop.CancelAfter(TimeSpan.FromSeconds(30));
                File.WriteAllText(path, "prior export");
                var cancel = new CancelAfterFrame(stop);
                await Assert.ThrowsAsync<OperationCanceledException>(() =>
                    ClipExport.SaveAsync(take, path, transparent, cancel, stop.Token));
                Assert.IsTrue(cancel.Started);
                Assert.AreEqual("prior export", File.ReadAllText(path));
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    private sealed class CancelAfterFrame(CancellationTokenSource source) : IProgress<int>
    {
        public bool Started { get; private set; }
        public void Report(int value)
        {
            Started = true;
            source.Cancel();
        }
    }

    [STATestMethod]
    [TestCategory("Media")]
    public async Task SilentVideoRoundTripKeepsOrientationAndTracksBothCues()
    {
        string? rendered = Environment.GetEnvironmentVariable("MFD_RENDER_DIR");
        var folder = rendered is null ? Directory.CreateTempSubdirectory() : Directory.CreateDirectory(rendered);
        var source = Path.Combine(folder.FullName, "手の動画 入力.mp4");
        var effect = Path.Combine(folder.FullName, "手の動画 出力.mp4");
        var clear = Path.Combine(folder.FullName, "動画レイヤー.apng");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        stop.CancelAfter(TimeSpan.FromSeconds(90));
        var progress = new Progress<int>();
        try
        {
            await ClipExport.SaveAsync(Input(), source, false, progress, stop.Token);
            var reader = await ClipSource.OpenAsync(source, stop.Token);
            Assert.AreEqual(2d, reader.Duration.TotalSeconds, 0.05);
            var preview = await reader.PreviewAsync(TimeSpan.FromSeconds(0.3), stop.Token);
            CheckOrientation(preview.Image);
            var show = await reader.AnalyzeAsync(TimeSpan.Zero, 48, new StudioProfile(), progress, stop.Token);
            Assert.AreEqual(48, show.Count);
            Assert.IsTrue(show.HasEffects);
            Assert.AreEqual(2, show.Events);
            var previewBuffer = new ClipBuffer();
            Assert.AreEqual(Gesture.Middle, show.At(20, previewBuffer).Live?.Pose);
            Assert.AreEqual(Gesture.DoubleMiddle, show.At(44, previewBuffer).Live?.Pose);
            Assert.IsNull(show.At(44, null).Photo);
            Assert.IsNull(show.At(44, previewBuffer).Camera);
            await ClipExport.SaveAsync(show, effect, false, progress, stop.Token);
            var playback = await ClipSource.OpenAsync(effect, stop.Token);
            Assert.AreEqual(2d, playback.Duration.TotalSeconds, 0.05);
            var decorated = await playback.PreviewAsync(TimeSpan.FromSeconds(1.8), stop.Token);
            Assert.AreEqual(960, decorated.Image.PixelWidth);
            Assert.AreEqual(540, decorated.Image.PixelHeight);
            if (rendered is not null)
                StageTests.Save(decorated.Image, Path.Combine(folder.FullName, "ClipPlayback.png"));
            await ClipExport.SaveAsync(show, clear, true, progress, stop.Token);
            using var stream = File.OpenRead(clear);
            var poster = new PngBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            int[] pixels = new int[poster.PixelWidth * poster.PixelHeight];
            poster.CopyPixels(pixels, poster.PixelWidth * 4, 0);
            Assert.IsGreaterThan(100_000, pixels.Count(p => p == 0));
            Assert.IsGreaterThan(1_000, pixels.Count(p => p != 0));
        }
        finally
        {
            if (rendered is null)
            {
                File.Delete(source);
                File.Delete(effect);
                File.Delete(clear);
                folder.Delete();
            }
        }
    }

    private static void CheckOrientation(BitmapSource image)
    {
        var top = new byte[4];
        var bottom = new byte[4];
        image.CopyPixels(new Int32Rect(30, 30, 1, 1), top, 4, 0);
        image.CopyPixels(new Int32Rect(30, image.PixelHeight - 30, 1, 1), bottom, 4, 0);
        Assert.IsGreaterThan(top[0] + 70, top[2]);
        Assert.IsGreaterThan(bottom[2] + 70, bottom[0]);
    }
}
