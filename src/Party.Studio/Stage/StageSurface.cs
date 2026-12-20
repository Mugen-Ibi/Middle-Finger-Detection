using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Party.Core;
using Party.Studio.Capture;

namespace Party.Studio.Stage;

internal enum DisplayMode { Studio, Green, Blue, Camera, Transparent }

internal sealed class StageScene
{
    public BitmapSource? Sample { get; set; }
    public Gesture SamplePose { get; set; }
    public Photo? Photo { get; set; }
    public Fingers PhotoTips
    {
        get
        {
            if (Photo is not { Pose: Gesture.Middle or Gesture.DoubleMiddle } picture)
                return default;
            var tracker = new FingerTracking();
            tracker.Update(picture.Hands, new(picture.Image.PixelWidth, picture.Image.PixelHeight, false), 0);
            return tracker.Visible;
        }
    }
    public BitmapSource? Camera { get; set; }
    public bool Mirror { get; set; }
    public bool Skeleton { get; set; }
    public bool ReducedMotion { get; set; }
    public HandFrame Hands { get; set; }
    public Fingers Fingers { get; set; }
    public FingerTrail Trail { get; } = new();
    public FingerStyle TipStyle { get; set; } = FingerStyle.None;
    public Cue? Live { get; set; }
    public Cue? Rehearsal { get; set; }
    public long Now { get; set; }

    public void ClearTracking()
    {
        Fingers = default;
        Trail.Clear();
        Hands = default;
        TipStyle = FingerStyle.None;
    }

    public bool Tick(long now)
    {
        Now = now;
        var program = Live;
        var preview = Rehearsal;
        if (Live?.Finished(now) == true)
            Live = null;
        if (Rehearsal?.Finished(now) == true)
            Rehearsal = null;
        if (Live != program || Rehearsal != preview)
            return true;
        return !ReducedMotion && (Live is not null || Rehearsal is not null ||
            (Fingers.Left.HasValue && TipStyle != FingerStyle.None));
    }
}

internal sealed class StageSurface : FrameworkElement
{
    private static readonly RectangleGeometry ClipBounds = new(new Rect(0, 0, 1280, 720));
    private static readonly Pen BoneOutline = Art.Stroke(Art.Ink, 6);
    private static readonly Pen BoneInk = Art.Stroke(Art.Mint, 3);
    private static readonly Pen Joint = Art.Stroke(Art.Ink, 2);

    static StageSurface() => ClipBounds.Freeze();

    public StageSurface()
    {
        Width = 1280;
        Height = 720;
        Focusable = false;
    }

    public StageScene? Scene { get; set; }
    public DisplayMode Mode { get; set; }

    protected override void OnRender(DrawingContext dc)
    {
        if (Scene is { } scene)
            Draw(dc, scene, Mode);
    }

    // A fixed design surface keeps the preview, capture window and exported PNG in registration.
    internal static void Draw(DrawingContext dc, StageScene scene, DisplayMode mode)
    {
        bool studio = mode == DisplayMode.Studio;
        bool camera = studio || mode == DisplayMode.Camera;
        var cue = studio ? scene.Rehearsal ?? scene.Live : scene.Live;
        var tips = scene.Fingers;
        var style = scene.TipStyle;
        dc.PushClip(ClipBounds);
        var backdrop = mode switch
        {
            DisplayMode.Green => Brushes.Lime,
            DisplayMode.Blue => Brushes.Blue,
            DisplayMode.Transparent => Brushes.Transparent,
            _ => Brushes.Black,
        };
        dc.DrawRectangle(backdrop, null, ClipBounds.Rect);
        if (camera && scene.Camera is { } bitmap)
        {
            var viewport = new Viewport(bitmap.PixelWidth, bitmap.PixelHeight, scene.Mirror);
            if (scene.Mirror)
                dc.PushTransform(new ScaleTransform(-1, 1, 640, 360));
            dc.DrawImage(bitmap, viewport.Bounds);
            if (scene.Mirror)
                dc.Pop();

            if (studio && scene.Skeleton)
            {
                DrawHand(dc, scene.Hands.First, viewport);
                DrawHand(dc, scene.Hands.Second, viewport);
            }
        }
        else if (studio && scene.Photo is { } picture)
        {
            var viewport = new Viewport(picture.Image.PixelWidth, picture.Image.PixelHeight, false);
            if (picture.Matte is { } matte)
            {
                dc.DrawRectangle(Art.Ink, null, ClipBounds.Rect);
                dc.DrawRectangle(matte, null, ClipBounds.Rect);
            }
            dc.DrawImage(picture.Image, viewport.Bounds);
            if (scene.Skeleton)
            {
                DrawHand(dc, picture.Hands.First, viewport);
                DrawHand(dc, picture.Hands.Second, viewport);
            }
            // An export can supply hand-adjusted anchors. The studio uses the detected ones.
            if (!tips.Left.HasValue && cue?.Pose == picture.Pose)
            {
                tips = scene.PhotoTips;
                style = cue.Settings.Finger;
            }
        }
        else if (studio && scene.Sample is { } sample)
        {
            dc.DrawImage(sample, ClipBounds.Rect);
            if (scene.SamplePose != Gesture.None && cue?.Pose != scene.SamplePose)
                cue = null;
            if (cue is not null)
            {
                tips = Fingers.Sample(cue.Pose);
                style = cue.Settings.Finger;
            }
        }

        cue?.DrawBackground(dc, scene.Now, scene.ReducedMotion);
        if (!studio || (scene.Sample is null && scene.Photo is null))
            cue?.DrawStamp(dc, scene.Now, scene.ReducedMotion);
        if (style != FingerStyle.None && tips.Left.HasValue)
        {
            if (!scene.ReducedMotion)
                scene.Trail.Draw(dc, style, scene.Now);
            FingerEffects.Draw(dc, tips, style, scene.ReducedMotion ? 0 : scene.Now, scene.ReducedMotion);
        }
        cue?.DrawCaption(dc, scene.Now, scene.ReducedMotion);
        dc.Pop();
    }

    private static void DrawHand(DrawingContext dc, Hand? hand, Viewport viewport)
    {
        if (hand is null)
            return;
        Span<Point> joints = stackalloc Point[21];
        for (int i = 0; i < joints.Length; i++)
            joints[i] = viewport.Map(hand.Points[i]);
        ReadOnlySpan<int> parent = [0, 0, 1, 2, 3, 0, 5, 6, 7, 5, 9, 10, 11, 9, 13, 14, 15, 13, 17, 18, 19];
        for (int i = 1; i < joints.Length; i++)
        {
            dc.DrawLine(BoneOutline, joints[i], joints[parent[i]]);
            dc.DrawLine(BoneInk, joints[i], joints[parent[i]]);
        }
        dc.DrawLine(BoneInk, joints[0], joints[17]);
        foreach (var point in joints)
            dc.DrawEllipse(Brushes.White, Joint, point, 4, 4);
    }
}
