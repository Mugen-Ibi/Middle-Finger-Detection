using System.Collections.Concurrent;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Party.Core;

namespace Party.Studio.Stage;

internal static class Art
{
    internal const string PackRoot = "pack://application:,,,/MiddleFingerDetection;component/";
    private static readonly ConcurrentDictionary<string, BitmapSource> Icons = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<Gesture, BitmapSource> Samples = new();

    public static BitmapSource Sample(Gesture pose) =>
        Samples.GetOrAdd(pose, static key => Load($"Art/{key}.png", 1280));

    public static BitmapSource Hand(Gesture pose)
    {
        string name = pose switch
        {
            Gesture.Like => "thumbs_up",
            Gesture.Dislike => "thumbs_down",
            Gesture.Peace => "victory_hand",
            Gesture.Rock => "sign_of_the_horns",
            _ => "middle_finger",
        };
        return Icon(name + "_3d_default");
    }

    public static BitmapSource Symbol(Effect effect) => Icon(effect switch
    {
        Effect.Fire => "fire_3d",
        Effect.Confetti => "party_popper_3d",
        Effect.Stars => "sparkles_3d",
        Effect.Hearts => "red_heart_3d",
        Effect.Bubbles => "bubbles_3d",
        _ => "collision_3d",
    });

    private static BitmapSource Icon(string name) =>
        Icons.GetOrAdd(name, static key => Load($"Art/Fluent/{key}.png", 0));

    private static BitmapImage Load(string resource, int width)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.UriSource = new Uri(PackRoot + resource);
        image.DecodePixelWidth = width;
        image.EndInit();
        image.Freeze();
        return image;
    }

    public static SolidColorBrush Color(Tint tint) => tint switch
    {
        Tint.Coral => Coral,
        Tint.Pink => Pink,
        Tint.Violet => Violet,
        Tint.Sky => Sky,
        Tint.Mint => Mint,
        Tint.White => Brushes.White,
        _ => Amber,
    };

    public static readonly SolidColorBrush Ink = Brush(0x211832);
    public static readonly SolidColorBrush Amber = Brush(0xFFD339);
    public static readonly SolidColorBrush Coral = Brush(0xFF5938);
    public static readonly SolidColorBrush Pink = Brush(0xFF4A9A);
    public static readonly SolidColorBrush Violet = Brush(0x9254FF);
    public static readonly SolidColorBrush Sky = Brush(0x30BBFF);
    public static readonly SolidColorBrush Mint = Brush(0x25DAB6);

    public static SolidColorBrush Brush(uint rgb)
    {
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb((byte)(rgb >> 16),
            (byte)(rgb >> 8), (byte)rgb));
        brush.Freeze();
        return brush;
    }

    public static Pen Stroke(Brush color, double width)
    {
        var pen = new Pen(color, width)
        {
            LineJoin = PenLineJoin.Round,
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        pen.Freeze();
        return pen;
    }

    public static Geometry Shape(string path)
    {
        var shape = Geometry.Parse(path);
        shape.Freeze();
        return shape;
    }
}
