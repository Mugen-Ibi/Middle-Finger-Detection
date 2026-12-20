namespace Party.Core;

public readonly record struct Detection(Gesture Pose, float Progress, Gesture Fired);

/// <summary>One reaction per hold, using capture times from one monotonic clock.</summary>
public sealed class HoldGate
{
    public const int MaxFrameGapMs = 240;
    public const int ReleaseMs = 360;
    private const int MissToleranceMs = 120;
    private Gesture candidate;
    private Gesture locked;
    private long? lastFrame;
    private long lastSeen;
    private long lockedSeen;
    private long held;
    private bool missed;

    public void Reset()
    {
        candidate = locked = Gesture.None;
        held = 0;
        missed = false;
        lastFrame = null;
    }

    public Detection Observe(Gesture pose, long now, int requiredMs)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(requiredMs);
        if (lastFrame is long prior && (now < prior || now - prior > MaxFrameGapMs))
            Reset();

        long elapsed = now - (lastFrame ?? now);
        lastFrame = now;

        // Check release before accepting a returning pose. A camera need not provide
        // a neutral sample at the exact instant the release threshold is crossed.
        if (locked != Gesture.None && now - lockedSeen >= ReleaseMs)
            locked = Gesture.None;
        bool family = locked is Gesture.Middle or Gesture.DoubleMiddle &&
            pose is Gesture.Middle or Gesture.DoubleMiddle;
        if (locked != Gesture.None && (pose == locked || family))
        {
            lockedSeen = now;
            if (locked != Gesture.Middle || pose != Gesture.DoubleMiddle)
            {
                candidate = Gesture.None;
                return new(pose, 1, Gesture.None);
            }
        }

        if (pose == Gesture.None)
        {
            missed = true;
            if (now - lastSeen > MissToleranceMs)
                candidate = Gesture.None;
            return default;
        }

        // Never count the time spent in a missing observation as evidence.
        if (pose != candidate || (missed && now - lastSeen > MissToleranceMs))
            held = 0;
        else if (!missed)
            held += elapsed;
        missed = false;
        candidate = pose;
        lastSeen = now;

        if (held < requiredMs || (locked != Gesture.None && !family))
            return new(pose, Math.Min(0.99f, (float)held / requiredMs), Gesture.None);

        locked = pose;
        lockedSeen = now;
        candidate = Gesture.None;
        return new(pose, 1, pose);
    }
}
