using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Party.Core;
using Party.Studio.Capture;

namespace Party.Studio.Stage;

// An export is a frozen composition, never the live studio scene. Only a deliberate
// choice of "写真に合成" passes the loaded photo. A transparent overlay needs just coordinates.
internal sealed record Sticker(Gesture Pose, Reaction Reaction, bool IncludeHand = true,
    Fingers Anchors = default, Photo? Backdrop = null, int? SelectedTime = null)
{
    private const int FrameRate = 24;

    public DisplayMode Mode => Backdrop is null ? DisplayMode.Transparent : DisplayMode.Studio;
    public int PosterMs => SelectedTime ?? Math.Max(350, Reaction.DurationMs / 4);

    public StageScene CreateScene() => new()
    {
        Live = new Cue(Pose, Reaction, 0, Anchors, stamp: IncludeHand),
        Now = PosterMs,
        Photo = Backdrop,
        Fingers = Anchors,
        TipStyle = Anchors.Pose == Pose ? Reaction.Finger : FingerStyle.None,
    };

    public Task SaveAsync(string path, bool animate, IProgress<int> progress, CancellationToken cancellationToken) =>
        ExportWorker.RunAsync(() =>
        {
            AtomicFile.Write(path, stream =>
            {
                if (animate)
                    Animate(stream, progress, cancellationToken);
                else
                    Export(stream);
            }, cancellationToken);
            return Task.CompletedTask;
        }, cancellationToken);

    public void Export(Stream destination)
    {
        var image = new RenderTargetBitmap(1920, 1080, 144, 144, PixelFormats.Pbgra32);
        Render(image, CreateScene(), PosterMs);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        encoder.Save(destination);
    }

    private void Animate(Stream destination, IProgress<int> progress, CancellationToken cancellationToken)
    {
        int frames = (int)Math.Round(Reaction.DurationMs * FrameRate / 1000d);
        var scene = CreateScene();
        var image = new RenderTargetBitmap(960, 540, 72, 72, PixelFormats.Pbgra32);
        using var encoder = new AnimatedPng(destination, image.PixelWidth, image.PixelHeight, frames);
        Render(image, scene, PosterMs);
        encoder.WritePoster(image);
        for (int i = 0; i < frames; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Render(image, scene, (long)Math.Round(i * 1000d / FrameRate));
            encoder.WriteFrame(image, FrameRate);
            progress.Report((i + 1) * 100 / frames);
        }
        encoder.Finish();
    }

    private void Render(RenderTargetBitmap image, StageScene scene, long timestamp)
    {
        scene.Now = timestamp;
        ExportWorker.Render(image, scene, Mode);
    }
}
