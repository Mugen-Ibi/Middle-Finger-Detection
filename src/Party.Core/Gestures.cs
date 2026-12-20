using System.Numerics;

namespace Party.Core;

public enum Gesture
{
    None,
    Middle,
    DoubleMiddle,
    Like,
    Peace,
    Rock,
    Dislike,
}

/// <summary>Camera-space pixels before display mirroring. Point indices follow MediaPipe Hands.</summary>
public sealed class Hand
{
    private readonly Vector2[] points;

    public Hand(ReadOnlySpan<Vector2> pixels, ReadOnlySpan<Vector3> world)
    {
        if (pixels.Length != 21 || world.Length != 21)
            throw new ArgumentException("A hand requires 21 landmarks in both spaces.");

        points = pixels.ToArray();
        Gesture = Gestures.Classify(world, pixels);
    }

    public ReadOnlySpan<Vector2> Points => points;
    public Gesture Gesture { get; }
}

public static class Gestures
{
    public static Gesture Combine(Gesture first, Gesture second) => (first, second) switch
    {
        (Gesture.Middle, Gesture.Middle) => Gesture.DoubleMiddle,
        (Gesture.None, _) => second,
        (_, Gesture.None) => first,
        _ when first == second => first,
        _ => Gesture.None,
    };

    /// <summary>Use the model's 3D joints for flexion. Only thumb direction depends on the screen.</summary>
    public static Gesture Classify(ReadOnlySpan<Vector3> world, ReadOnlySpan<Vector2> pixels)
    {
        if (world.Length != 21 || pixels.Length != 21)
            return Gesture.None;

        for (var i = 0; i < 21; i++)
        {
            if (!float.IsFinite(world[i].LengthSquared()) || !float.IsFinite(pixels[i].LengthSquared()))
                return Gesture.None;
        }

        var palm = Vector3.Distance(world[5], world[17]);
        if (palm < 1e-6f)
            return Gesture.None;

        var raised = 0;
        for (var finger = 0; finger < 4; finger++)
        {
            int mcp = 5 + finger * 4;
            var a = world[mcp + 1] - world[mcp];
            var b = world[mcp + 2] - world[mcp + 1];
            var c = world[mcp + 3] - world[mcp + 2];
            float first = a.Length(), second = b.Length(), last = c.Length();
            if (Math.Min(first, Math.Min(second, last)) < palm * 0.025f)
                return Gesture.None;

            float reach = (a + b + c).Length() / (first + second + last);
            float pip = Vector3.Dot(a, b) / (first * second);
            float dip = Vector3.Dot(b, c) / (second * last);
            float baseDistance = Vector3.Distance(world[0], world[mcp + 1]);
            float tipDistance = Vector3.Distance(world[0], world[mcp + 3]);

            if (reach > 0.86f && pip > 0.42f && dip > 0.40f && tipDistance > 1.06f * baseDistance)
                raised |= 1 << finger;
            else if (reach > 0.78f && pip > 0.28f && dip > 0.18f && tipDistance > baseDistance)
                return Gesture.None; // A partly extended neighbour is ambiguous.
        }

        return raised switch
        {
            0b0010 => Gesture.Middle,
            0b0011 => Gesture.Peace,
            0b1001 => Gesture.Rock,
            0 => Thumb(world, pixels, palm),
            _ => Gesture.None,
        };
    }

    private static Gesture Thumb(ReadOnlySpan<Vector3> world, ReadOnlySpan<Vector2> pixels, float palm)
    {
        var proximal = world[3] - world[2];
        var distal = world[4] - world[3];
        var thumb = pixels[4] - pixels[2];
        // The thumb can curve sideways. Include the index-to-pinky axis of the fist,
        // falling back naturally to the thumb when the knuckles overlap in the image.
        var direction = thumb + 0.65f * (pixels[5] - pixels[17]);
        if (Math.Min(proximal.Length(), distal.Length()) < 0.04f * palm ||
            Vector3.Dot(proximal, distal) < proximal.Length() * distal.Length() * 0.72f ||
            Vector3.Distance(world[4], world[5]) < 0.70f * palm ||
            thumb.LengthSquared() <= 1e-8f || Math.Abs(thumb.Y) < 0.48f * thumb.Length() ||
            direction.Y * thumb.Y <= 0 || Math.Abs(direction.Y) < 0.73f * direction.Length())
            return Gesture.None;

        // A grip can look like a fist with a straight thumb in 3D. Its tip also
        // has to clear the fingers in the requested screen direction.
        float clearance = 0.30f * thumb.Length();
        for (int i = 5; i < 21; i++)
        {
            float gap = (pixels[4].Y - pixels[i].Y) * Math.Sign(direction.Y);
            if (gap < clearance)
                return Gesture.None;
        }

        return direction.Y < 0 ? Gesture.Like : Gesture.Dislike;
    }
}
