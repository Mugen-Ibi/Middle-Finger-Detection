using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Party.Core;
using Party.Studio.Capture;

namespace Party.Studio.Stage;

/// <summary>One short, silent take. Seek and export use frame time, independent of decoder speed.</summary>
internal sealed class ClipSequence(StudioProfile profile)
{
    public const int FrameRate = 24;
    public const int Width = 960;
    public const int Height = 540;
    public const int MaxSeconds = 5;

    private sealed record Shot(BitmapSource Picture, Fingers Fingers, FingerStyle Style, Cue? Cue);

    private readonly List<Shot> shots = [];
    private readonly FingerTracking tracking = new();
    private readonly HoldGate gate = new();
    private Cue? live;
    private int? poster;

    public int Count => shots.Count;
    public int Events { get; private set; }
    public int Poster => Math.Min(Count - 1, poster ?? Count / 2);
    public bool HasEffects { get; private set; }

    public static TimeSpan Time(int index) => TimeSpan.FromTicks((long)index * TimeSpan.TicksPerSecond / FrameRate);
    private static long Millis(int index) => (long)Math.Round(index * 1000d / FrameRate);

    public void Append(BitmapSource picture, HandFrame hands)
    {
        if (Count >= MaxSeconds * FrameRate)
            throw new InvalidOperationException("Clip length limit exceeded.");
        long now = Millis(Count);
        tracking.Update(hands, new Viewport(picture.PixelWidth, picture.PixelHeight, false), now);
        var tips = tracking.Visible;
        var style = tips.Pose != Gesture.None && profile.Reactions[tips.Pose].Enabled
            ? profile.Reactions[tips.Pose].Finger : FingerStyle.None;
        var pose = hands.Pose;
        if (pose != Gesture.None && !profile.Reactions[pose].Enabled)
            pose = Gesture.None;
        var fire = gate.Observe(pose, now, profile.HoldMs).Fired;
        if (live?.Finished(now) == true)
            live = null;
        if (fire != Gesture.None)
        {
            live = new Cue(fire, profile.Reactions[fire], now, tips);
            Events++;
            poster ??= Count + FrameRate / 3;
        }
        HasEffects |= style != FingerStyle.None || live is not null;
        shots.Add(new(picture, tips, style, live));
    }

    public StageScene At(int index, ClipBuffer? footage, bool reducedMotion = false)
    {
        var frame = shots[index];
        var scene = new StageScene
        {
            Photo = footage?.Read(frame.Picture),
            Now = Millis(index),
            Fingers = frame.Fingers,
            TipStyle = frame.Style,
            Live = frame.Cue,
            ReducedMotion = reducedMotion,
        };
        if (!reducedMotion)
            for (int i = Math.Max(0, index - 6); i <= index; i++)
                scene.Trail.Record(shots[i].Fingers, shots[i].Style, Millis(i));
        return scene;
    }
}

/// <summary>One mutable surface per renderer. A scene borrows it until the next seek.</summary>
internal sealed class ClipBuffer
{
    private Photo? picture;

    public Photo Read(BitmapSource source)
    {
        int width = source.PixelWidth;
        int height = source.PixelHeight;
        if (picture?.Image is not WriteableBitmap bitmap || bitmap.PixelWidth != width || bitmap.PixelHeight != height)
        {
            bitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgr32, null);
            picture = new Photo(bitmap, default, Gesture.None);
        }
        var rect = new Int32Rect(0, 0, width, height);
        bitmap.Lock();
        try
        {
            int stride = bitmap.BackBufferStride;
            source.CopyPixels(rect, bitmap.BackBuffer, stride * height, stride);
            bitmap.AddDirtyRect(rect);
        }
        finally
        {
            bitmap.Unlock();
        }
        return picture;
    }
}
