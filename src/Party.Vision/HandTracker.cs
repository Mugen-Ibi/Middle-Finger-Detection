using System.Numerics;
using Microsoft.ML.OnnxRuntime;
using Party.Core;

namespace Party.Vision;

/// <summary>One instance per video stream. Call from a single consumer, never the UI thread.</summary>
public sealed class HandTracker : IDisposable
{
    private const int Side = 224;
    private readonly PalmDetector palms;
    private readonly TensorModel landmarks;
    private HandFrame previous;
    private int previousWidth;
    private int previousHeight;
    private int framesUntilSearch;
    private int searchIndex;
    private float acquiredSize;
    private bool monochrome;
    private bool closeUp;
    private bool disposed;

    public HandTracker()
    {
        // 1DS must be disabled before the native library creates its global environment.
        Environment.SetEnvironmentVariable("ORT_DISABLE_TELEMETRY", "1");
        OrtEnv.Instance().DisableTelemetryEvents();
        palms = new();
        try
        {
            landmarks = new("handpose_estimation_mediapipe_2023feb", Side, "Identity", "Identity_1", "Identity_3");
        }
        catch
        {
            palms.Dispose();
            throw;
        }
    }

    /// <summary>Run both embedded networks on a synthetic blank frame, then reset tracking.</summary>
    public bool CheckModels()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        const int width = 320, height = 180;
        byte[] empty = new byte[width * height * 4];
        Reset();
        var frame = Process(empty, width, height);
        var hand = ReadHand(empty, width, height, new(new Vector2(width, height) / 2, Vector2.UnitY, height));
        Reset();
        return frame.Count == 0 && hand is null && float.IsFinite(landmarks.Output(1)[0]);
    }

    public void Reset()
    {
        previous = default;
        framesUntilSearch = 0;
        searchIndex = 0;
        acquiredSize = 0;
        monochrome = false;
        closeUp = false;
    }

    public HandFrame Process(ReadOnlySpan<byte> bgra, int width, int height)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (width < 2 || height < 2 || width > 16384 || height > 16384 || bgra.Length != width * height * 4)
            throw new ArgumentException("Expected a contiguous BGRA32 frame.", nameof(bgra));

        if (width != previousWidth || height != previousHeight)
        {
            Reset();
            previousWidth = width;
            previousHeight = height;
        }

        if (previous.Count == 0 && searchIndex == 0)
            monochrome = SingleColorLighting(bgra);

        if (closeUp)
        {
            if (ReadCloseUp(bgra, width, height) is { } near)
                return previous = new(near, null);
            Reset();
        }

        Hand? first = null, second = null;
        if (previous.First is Hand a)
            first = ReadHand(bgra, width, height, Crop.Track(a.Points));
        if (previous.Second is Hand b && ReadHand(bgra, width, height, Crop.Track(b.Points)) is Hand next)
            AddUnique(ref first, ref second, next);

        if (first is null || (second is null && (--framesUntilSearch <= 0 || previous.Count != 1)))
        {
            Span<Crop> found = stackalloc Crop[3];
            // A cut-off palm at a tile edge must not pin the search to the other
            // side forever. Keep searching normally until one pose is recognized.
            var anchor = first?.Gesture == Gesture.None ? null : first;
            var region = SearchRegion(width, height, anchor);
            int count = palms.Find(bgra, width, height, region, found, monochrome);
            for (int i = 0; i < count && second is null; ++i)
            {
                if (anchor is not null && Vector2.Distance(found[i].Center, anchor.Points[9]) < 0.23f * found[i].Size)
                    continue;
                if (ReadHand(bgra, width, height, found[i]) is Hand hand)
                    AddUnique(ref first, ref second, hand);
            }
            // Spend one extra search immediately after acquisition so two raised hands
            // can arm the double effect together, before the single hold completes.
            if (first is { Gesture: not Gesture.None } && previous.Count == 0)
            {
                acquiredSize = region.Size;
                searchIndex = 1;
                framesUntilSearch = 1;
            }
            else
                framesUntilSearch = previous.Count == 0 ? 1 : 2;
        }

        // Only after the full frame and normal tiles have failed. An extreme
        // close-up can show the entire middle finger but none of the wrist.
        if (first is null && searchIndex == 4 && ReadCloseUp(bgra, width, height) is { } cropped)
        {
            closeUp = true;
            first = cropped;
        }
        previous = new(first, second);
        return previous;
    }

    private Hand? ReadCloseUp(ReadOnlySpan<byte> pixels, int width, int height)
    {
        var crop = new Crop(new Vector2(width * 0.5f, height * 0.9f), Vector2.UnitY, height * 2);
        var hand = ReadHand(pixels, width, height, crop, padded: true);
        if (hand?.Gesture != Gesture.Middle)
            return null;
        // Without a palm detection, demand a much higher model score and
        // a large, upright, fully visible finger with the wrist out of frame.
        var p = hand.Points;
        var tip = p[12];
        var finger = p[9] - tip;
        if (p[0].Y < height || tip.X <= 0 || tip.X >= width || tip.Y < 0 ||
            finger.Y < height * 0.4f || Math.Abs(finger.X) > finger.Y * 0.55f)
            return null;
        return hand;
    }

    private static bool SingleColorLighting(ReadOnlySpan<byte> pixels)
    {
        // A saturated stage light can leave almost all the detail in one channel.
        // Sample a few hundred pixels and keep the user's displayed image untouched.
        int b = 0, g = 0, r = 0;
        int step = Math.Max(1, pixels.Length / 4096) * 4;
        for (int i = 0; i < pixels.Length; i += step)
        {
            b += pixels[i];
            g += pixels[i + 1];
            r += pixels[i + 2];
        }
        int peak = Math.Max(b, Math.Max(g, r));
        return peak > 4 * (b + g + r - peak);
    }

    private Crop SearchRegion(int width, int height, Hand? tracked)
    {
        // Scan one region at a time. The 192px detector otherwise loses small hands at 16:9.
        var center = new Vector2(width, height) / 2;
        int pass = searchIndex;
        searchIndex = (pass + 1) % (tracked is null ? 10 : 4);
        if (pass == 0)
            return new(center, Vector2.UnitY, Math.Max(width, height));
        if (pass >= 4)
        {
            // When the full frame and three normal tiles missed, search smaller
            // areas on subsequent frames. Keep the detector cost to one pass per frame.
            int column = (pass - 4) % 3 - 1;
            return pass < 7
                ? new(new(width * (0.5f + column * 0.26f), height * 0.52f), Vector2.UnitY, height * 0.53f)
                : new(new(width * (0.5f + column * 0.25f), height * 0.50f), Vector2.UnitY, height * 0.42f);
        }
        if (tracked is not null && acquiredSize > 0 && acquiredSize < height * 0.7f && pass == 1)
            return new(new(width - tracked.Points[9].X, tracked.Points[9].Y), Vector2.UnitY, acquiredSize);
        if (width <= height * 1.2f || (pass == 2 && tracked is null))
            return new(center, Vector2.UnitY, 0.82f * Math.Min(width, height));
        bool left = pass == 1;
        if (tracked is not null)
            left = tracked.Points[9].X > center.X;
        var focus = new Vector2(left ? width * 0.25f : width * 0.75f, center.Y);
        float zoom = tracked is null ? 0.82f : pass switch
        {
            1 => 0.82f,
            2 => 1.04f,
            _ => 1.28f,
        };
        return new(focus, Vector2.UnitY, height * zoom);
    }

    private static void AddUnique(ref Hand? first, ref Hand? second, Hand hand)
    {
        if (first is null)
        {
            first = hand;
            return;
        }

        // Two overlapping detector boxes must not turn one hand into a double gesture.
        var a = first.Points;
        var b = hand.Points;
        float distance = Vector2.Distance(a[0], b[0]) + Vector2.Distance(a[9], b[9]);
        float scale = Vector2.Distance(a[0], a[9]) + Vector2.Distance(b[0], b[9]);
        if (distance > scale * 0.5f)
            second = hand;
        else if (first.Gesture == Gesture.None && hand.Gesture != Gesture.None)
            first = hand;
    }

    private Hand? ReadHand(ReadOnlySpan<byte> pixels, int width, int height, Crop crop, bool padded = false)
    {
        if (!(crop.Size > 8 && crop.Size < 5 * Math.Max(width, height)) ||
            !float.IsFinite(crop.Center.LengthSquared() + crop.Down.LengthSquared()))
            return null;

        crop.Sample(pixels, width, height, landmarks.Input, Side, padded, monochrome);
        landmarks.Run();
        if (!(landmarks.Output(1)[0] >= (padded ? 0.93f : 0.55f)))
            return null;

        var positions = landmarks.Output(0);
        var coordinates = landmarks.Output(2);
        Span<Vector2> image = stackalloc Vector2[21];
        Span<Vector3> world = stackalloc Vector3[21];
        for (int i = 0; i < 21; ++i)
        {
            int j = i * 3;
            image[i] = crop.Map(new Vector2(positions[j], positions[j + 1]) / Side);
            world[i] = new Vector3(coordinates[j], coordinates[j + 1], coordinates[j + 2]);
            if (!float.IsFinite(image[i].LengthSquared()) || !float.IsFinite(world[i].LengthSquared()))
                return null;
        }
        if (image[9].X < 0 || image[9].Y < 0 || image[9].X >= width || image[9].Y >= height)
            return null;
        return new Hand(image, world);
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        landmarks.Dispose();
        palms.Dispose();
    }
}
