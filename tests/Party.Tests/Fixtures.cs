using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

[assembly: DoNotParallelize]

namespace Party.Tests;

internal static class Fixtures
{
    public const int Size = 512;

    public static BitmapSource Load(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", name + ".jpg");
        using var input = File.OpenRead(path);
        var decoder = new JpegBitmapDecoder(input, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
        return decoder.Frames[0];
    }

    public static byte[] Draw(BitmapSource image, double angle = 0, bool mirror = false, double brightness = 1,
        bool pair = false, int width = Size, int height = Size, double scale = 0.75, double x = 0.5, double y = 0.5)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.Gray, null, new Rect(0, 0, width, height));
            double k = Math.Min(width / (pair ? 2.0 : 1), height) * scale / Math.Max(image.PixelWidth, image.PixelHeight);
            var rect = new Rect(-image.PixelWidth * k * 0.5, -image.PixelHeight * k * 0.5,
                image.PixelWidth * k, image.PixelHeight * k);
            for (int i = 0; i < (pair ? 2 : 1); i++)
            {
                double center = pair ? (i == 0 ? x / 2 : 1 - x / 2) : x;
                dc.PushTransform(new TranslateTransform(width * center, height * y));
                dc.PushTransform(new ScaleTransform(mirror == (i == 0) ? -1 : 1, 1));
                dc.PushTransform(new RotateTransform(angle));
                dc.DrawImage(image, rect);
                dc.Pop();
                dc.Pop();
                dc.Pop();
            }
        }

        var result = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        result.Render(visual);
        var pixels = new byte[width * height * 4];
        result.CopyPixels(pixels, width * 4, 0);
        if (brightness != 1)
        {
            for (int i = 0; i < pixels.Length; ++i)
                if (i % 4 != 3)
                    pixels[i] = (byte)Math.Min(255, pixels[i] * brightness);
        }
        return pixels;
    }
}
