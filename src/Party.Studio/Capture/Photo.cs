using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Party.Core;
using Party.Vision;
using Windows.Graphics.Imaging;
using Decoder = Windows.Graphics.Imaging.BitmapDecoder;

namespace Party.Studio.Capture;

/// <summary>A one-shot local analysis. Only a downsized bitmap and its landmarks reach the preview.</summary>
internal sealed record Photo(BitmapSource Image, HandFrame Hands, Gesture Pose, string? SourcePath = null)
{
    // Stretch a tiny, dimmed color field behind portrait shots. This keeps the
    // entire hand inside the stage without cropping or reblurring every frame.
    public Brush? Matte { get; } = Image.PixelWidth * 9 == Image.PixelHeight * 16 ? null : CreateMatte(Image);

    private static ImageBrush CreateMatte(BitmapSource image)
    {
        var colors = new TransformedBitmap(image, new ScaleTransform(9d / image.PixelWidth, 6d / image.PixelHeight));
        var brush = new ImageBrush(colors) { Opacity = 0.6 };
        if (image.IsFrozen)
            brush.Freeze();
        return brush;
    }

    public static async Task<Photo> ReadAsync(string path, CancellationToken token)
    {
        string fullPath = LocalMedia.PathForRead(path);
        token.ThrowIfCancellationRequested();
        await using var file = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length is < 8 or > 32 * 1024 * 1024)
            throw new InvalidDataException("Unsupported image file size.");

        byte[] signature = new byte[8];
        await file.ReadExactlyAsync(signature, token);
        file.Position = 0;
        Guid format = signature.AsSpan().SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })
            ? Decoder.PngDecoderId
            : signature is [0xFF, 0xD8, 0xFF, ..] ? Decoder.JpegDecoderId
            : throw new InvalidDataException("Expected PNG or JPEG.");
        using var input = file.AsRandomAccessStream();
        var decoder = await Decoder.CreateAsync(format, input).AsTask(token);
        if (decoder.PixelWidth is < 16 or > 10000 || decoder.PixelHeight is < 16 or > 10000 ||
            (long)decoder.PixelWidth * decoder.PixelHeight > 40_000_000)
            throw new InvalidDataException("Unsupported image dimensions.");

        double scale = Math.Min(1, 1280d / Math.Max(decoder.PixelWidth, decoder.PixelHeight));
        var transform = new BitmapTransform
        {
            ScaledWidth = Math.Max(2, (uint)Math.Round(decoder.PixelWidth * scale)),
            ScaledHeight = Math.Max(2, (uint)Math.Round(decoder.PixelHeight * scale)),
            InterpolationMode = BitmapInterpolationMode.Fant,
        };
        using var picture = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
            transform, ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage).AsTask(token);
        int width = picture.PixelWidth, height = picture.PixelHeight;
        byte[] pixels = new byte[checked(width * height * 4)];
        try
        {
            picture.CopyToBuffer(pixels.AsBuffer());
            // Composite transparent pixels onto the same neutral matte used for inference.
            for (int i = 0; i < pixels.Length; i += 4)
            {
                int matte = (255 - pixels[i + 3]) / 2;
                for (int channel = 0; channel < 3; channel++)
                    pixels[i + channel] = (byte)Math.Min(255, pixels[i + channel] + matte);
                pixels[i + 3] = 255;
            }
            var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
            bitmap.Freeze();

            token.ThrowIfCancellationRequested();
            using var tracker = new HandTracker();
            // Let the detector scan its different regions and the crop settle. Avoid
            // triggering from one unstable observation on an otherwise neutral photo.
            var samples = new List<HandFrame>(14);
            for (int i = 0; i < 14; ++i)
            {
                token.ThrowIfCancellationRequested();
                var frame = tracker.Process(pixels, width, height);
                if (frame.Count != 0 || samples.Count > 0)
                    samples.Add(frame);
                if (samples.Count == 10)
                    break;
            }
            if (samples.Count == 0)
                return new(bitmap, default, Gesture.None, fullPath);
            var stable = samples.GroupBy(frame => frame.Pose).MaxBy(group => group.Count())!;
            return stable.Count() >= 5 && stable.Key != Gesture.None
                ? new(bitmap, stable.Last(), stable.Key, fullPath)
                : new(bitmap, samples.MaxBy(sample => sample.Count), Gesture.None, fullPath);
        }
        finally
        {
            Array.Clear(pixels);
        }
    }
}
