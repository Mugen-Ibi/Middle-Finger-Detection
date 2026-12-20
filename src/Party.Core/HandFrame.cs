namespace Party.Core;

public readonly record struct HandFrame(Hand? First, Hand? Second)
{
    public int Count => (First is null ? 0 : 1) + (Second is null ? 0 : 1);
    public Gesture Pose => Gestures.Combine(First?.Gesture ?? Gesture.None, Second?.Gesture ?? Gesture.None);
}
