using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Party.Core;
using Party.Studio.Capture;
using Party.Studio.Stage;

namespace Party.Tests;

[TestClass]
public sealed class StageTests
{
    [AssemblyInitialize]
    public static void Initialize(TestContext context)
    {
        // The test runner has no App.xaml entry point to register the WPF pack scheme.
        _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
        _ = Application.ResourceAssembly;
    }

    [STATestMethod]
    public void BothMiddleReactionsUseTheStudioStage()
    {
        string? folder = Environment.GetEnvironmentVariable("MFD_DEMO_DIR");
        if (folder is not null)
            Directory.CreateDirectory(folder);
        using var raw = folder is null ? null : File.Create(Path.Combine(folder, "preview.bgra"));
        const int w = 1280, h = 720, fps = 30;
        var pixels = new byte[w * h * 4];
        var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        foreach (var pose in new[] { Gesture.Middle, Gesture.DoubleMiddle })
        {
            var reaction = Reaction.Default(pose);
            var scene = new StageScene
            {
                Sample = Art.Sample(pose),
                SamplePose = pose,
                Rehearsal = new Cue(pose, reaction, 0, Fingers.Sample(pose)),
            };
            int frames = reaction.DurationMs * fps / 1000;
            for (int i = 0; i < frames; i += raw is null ? frames / 4 : 1)
            {
                scene.Tick(1000 * i / fps);
                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen())
                    StageSurface.Draw(dc, scene, DisplayMode.Studio);
                bitmap.Clear();
                bitmap.Render(visual);
                bitmap.CopyPixels(pixels, w * 4, 0);
                Assert.AreEqual((byte)255, pixels[(w * h / 2 + w / 2) * 4 + 3]);
                raw?.Write(pixels);
            }
        }
    }

    [STATestMethod]
    public void RenderEveryCue()
    {
        var folder = Environment.GetEnvironmentVariable("MFD_RENDER_DIR");
        if (folder is not null)
            Directory.CreateDirectory(folder);
        foreach (var pose in StudioProfile.Pads)
        {
            var settings = Reaction.Default(pose);
            var scene = new StageScene
            {
                Sample = Art.Sample(pose),
                Rehearsal = new Cue(pose, settings, 0, Fingers.Sample(pose)),
            };
            var start = Render(scene, DisplayMode.Studio);
            scene.Tick(520);
            var middle = Render(scene, DisplayMode.Studio);
            Assert.IsFalse(Pixels(start).SequenceEqual(Pixels(middle)));
            if (folder is not null)
                Save(middle, Path.Combine(folder, $"{pose}.png"));
            scene.Tick(settings.DurationMs);
            Assert.IsNull(scene.Rehearsal);
        }
    }

    [STATestMethod]
    public void ProgramIsCleanAndOptIn()
    {
        var scene = new StageScene
        {
            Sample = Art.Sample(Gesture.Middle),
            Rehearsal = new Cue(Gesture.Middle, Reaction.Default(Gesture.Middle), 0),
            Now = 520,
            Skeleton = true,
        };
        AssertSolid(scene, DisplayMode.Camera, 0xFF000000);
        AssertSolid(scene, DisplayMode.Green, 0xFF00FF00);
        AssertSolid(scene, DisplayMode.Blue, 0xFF0000FF);
        scene.Photo = new(Fixtures.Load("middle_back"), default, Gesture.Middle);
        AssertSolid(scene, DisplayMode.Camera, 0xFF000000);
        AssertSolid(scene, DisplayMode.Green, 0xFF00FF00);
        AssertSolid(scene, DisplayMode.Blue, 0xFF0000FF);
        scene.Photo = null;
        scene.Camera = Fixtures.Load("fist");
        AssertSolid(scene, DisplayMode.Green, 0xFF00FF00);
        AssertSolid(scene, DisplayMode.Blue, 0xFF0000FF);
        Assert.IsTrue(Pixels(Render(scene, DisplayMode.Camera)).Any(p => p != 0xFF000000));
    }

    [STATestMethod]
    public void FingerStylesFollowBothHandsAndRespectStillMode()
    {
        string? folder = Environment.GetEnvironmentVariable("MFD_RENDER_DIR");
        foreach (var gesture in new[] { Gesture.Middle, Gesture.DoubleMiddle })
        {
            var scene = new StageScene { Fingers = Fingers.Sample(gesture), Now = 720 };
            foreach (var style in Enum.GetValues<FingerStyle>())
            {
                scene.TipStyle = style;
                scene.ReducedMotion = false;
                var foreground = Pixels(Render(scene, DisplayMode.Transparent));
                int left = 0, right = 0;
                for (int i = 0; i < foreground.Length; ++i)
                {
                    if (foreground[i] == 0)
                        continue;
                    if (i % 800 < 400)
                        left++;
                    else
                        right++;
                }
                Assert.AreEqual(style != FingerStyle.None, left > 50, $"{gesture}/{style} L");
                Assert.AreEqual(style != FingerStyle.None && gesture == Gesture.DoubleMiddle, right > 50, $"{gesture}/{style} R");
                if (folder is not null)
                {
                    Directory.CreateDirectory(folder);
                    scene.Sample = Art.Sample(gesture);
                    Save(Render(scene, DisplayMode.Studio), Path.Combine(folder, $"{gesture}-{style}.png"));
                    scene.Sample = null;
                }
                scene.ReducedMotion = true;
                scene.Now = 100;
                var before = Pixels(Render(scene, DisplayMode.Transparent));
                scene.Now = 720;
                Assert.IsTrue(before.SequenceEqual(Pixels(Render(scene, DisplayMode.Transparent))));
            }
        }
    }

    [STATestMethod]
    public void CloseUpKeepsFlameVisibleBelowTheEdge()
    {
        var load = Task.Run(() => Photo.ReadAsync(Path.Combine(AppContext.BaseDirectory, "fixtures", "middle_close.jpg"),
            CancellationToken.None));
        var photo = load.GetAwaiter().GetResult();
        var tips = new StageScene { Photo = photo }.PhotoTips;
        Assert.IsNotNull(tips.Left);
        var onlyFire = new StageScene { Fingers = tips, TipStyle = FingerStyle.Fire, ReducedMotion = true };
        var pixels = Pixels(Render(onlyFire, DisplayMode.Transparent));
        Assert.IsTrue(pixels.Count(p => p != 0) > 1500);
        Assert.IsFalse(pixels.Take(800).Any(p => p != 0), "The edge clips the flame.");
        var folder = Environment.GetEnvironmentVariable("MFD_RENDER_DIR");
        if (folder is not null)
        {
            Directory.CreateDirectory(folder);
            var stamp = new Sticker(Gesture.Middle, Reaction.Default(Gesture.Middle), false, tips, photo);
            Save(Render(stamp.CreateScene(), stamp.Mode), Path.Combine(folder, "CloseUp.png"));
        }
    }

    [STATestMethod]
    public void TrailsFollowEachTipThenFadeWithoutJoiningSeparatePoses()
    {
        var left = new Finger(new(320, 400), new(320, 260));
        var right = new Finger(new(960, 400), new(960, 260));
        var pose = new Fingers(left, right);
        var scene = new StageScene { Fingers = pose, Now = 100, TipStyle = FingerStyle.Lightning };
        var plain = Pixels(Render(scene, DisplayMode.Transparent));
        var away = new Fingers(left with { Tip = new(150, 310) }, right with { Tip = new(1130, 310) });
        scene.Trail.Record(away, scene.TipStyle, 0);
        scene.Trail.Record(pose, scene.TipStyle, 100);
        var moving = Pixels(Render(scene, DisplayMode.Transparent));
        Assert.IsTrue(moving.Where((v, i) => v != plain[i] && i % 800 < 175).Count() > 100);
        Assert.IsTrue(moving.Where((v, i) => v != plain[i] && i % 800 > 625).Count() > 100);
        scene.ReducedMotion = true;
        var reduced = Pixels(Render(scene, DisplayMode.Transparent));
        scene.Now = 420;
        scene.ReducedMotion = false;
        var faded = Pixels(Render(scene, DisplayMode.Transparent));
        scene.Trail.Clear();
        Assert.IsTrue(faded.SequenceEqual(Pixels(Render(scene, DisplayMode.Transparent))));
        scene.ReducedMotion = true;
        Assert.IsTrue(reduced.SequenceEqual(Pixels(Render(scene, DisplayMode.Transparent))));
        scene.ReducedMotion = false;
        scene.Trail.Record(away, scene.TipStyle, 330);
        scene.Trail.Record(new(left), scene.TipStyle, 370);
        scene.Trail.Record(pose, scene.TipStyle, 420);
        Assert.IsTrue(faded.SequenceEqual(Pixels(Render(scene, DisplayMode.Transparent))));
    }

    [STATestMethod]
    public void OnlyEffectPixelsGoToTransparentPng()
    {
        using var file = new MemoryStream();
        new Sticker(Gesture.DoubleMiddle, Reaction.Default(Gesture.DoubleMiddle) with { Caption = "両手でダブル！" }).Export(file);
        file.Position = 0;
        var png = new PngBitmapDecoder(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        Assert.AreEqual(1920, png.PixelWidth);
        Assert.AreEqual(1080, png.PixelHeight);
        var pixels = Pixels(png);
        Assert.IsTrue(pixels.Count(v => (v & 0xFF000000) == 0) > pixels.Length / 2);
        Assert.IsTrue(pixels.Count(v => (v >> 24) == 255) > 30000);
        var folder = Environment.GetEnvironmentVariable("MFD_RENDER_DIR");
        if (folder is not null)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "Export.png"), file.ToArray());
        }
    }

    internal static void AssertSolid(StageScene scene, DisplayMode mode, uint color) =>
        Assert.IsTrue(Pixels(Render(scene, mode)).All(p => p == color));

    private static uint[] Pixels(BitmapSource image)
    {
        var pixels = new uint[image.PixelWidth * image.PixelHeight];
        image.CopyPixels(pixels, image.PixelWidth * 4, 0);
        return pixels;
    }

    private static RenderTargetBitmap Render(StageScene scene, DisplayMode mode)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
            StageSurface.Draw(dc, scene, mode);
        var output = new RenderTargetBitmap(800, 450, 60, 60, PixelFormats.Pbgra32);
        output.Render(visual);
        return output;
    }

    internal static void Save(BitmapSource image, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var file = File.Create(path);
        encoder.Save(file);
    }
}
