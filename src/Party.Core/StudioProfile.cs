using System.Text;

namespace Party.Core;

public enum Effect
{
    Impact,
    Fire,
    Confetti,
    Stars,
    Hearts,
    Bubbles,
}

public enum FingerStyle
{
    Fire,
    Lightning,
    Tape,
    Star,
    Heart,
    Laser,
    Fireworks,
    None,
}

public enum Tint
{
    Amber,
    Coral,
    Pink,
    Violet,
    Sky,
    Mint,
    White,
}

/// <summary>A cue is immutable so that editing a pad does not mutate an on-air reaction.</summary>
public sealed record Reaction(bool Enabled, string Caption, Effect Effect, FingerStyle Finger, Tint Tint, int DurationMs)
{
    public const int MaxCaptionLength = 32;

    public static Reaction Default(Gesture gesture) => gesture switch
    {
        Gesture.Middle => new(true, "F**K!", Effect.Impact, FingerStyle.Fire, Tint.Amber, 2500),
        Gesture.DoubleMiddle => new(true, "DOUBLE!!", Effect.Fire, FingerStyle.Lightning, Tint.Pink, 3000),
        Gesture.Like => new(true, "NICE!", Effect.Confetti, FingerStyle.None, Tint.Amber, 2500),
        Gesture.Peace => new(true, "YAY!", Effect.Hearts, FingerStyle.None, Tint.Pink, 2500),
        Gesture.Rock => new(true, "ROCK ON!", Effect.Stars, FingerStyle.None, Tint.Coral, 2000),
        Gesture.Dislike => new(true, "NOPE...", Effect.Bubbles, FingerStyle.None, Tint.Sky, 2000),
        _ => throw new ArgumentOutOfRangeException(nameof(gesture)),
    };

    internal Reaction Validated(Gesture gesture)
    {
        var fallback = Default(gesture);
        var clean = new StringBuilder();
        foreach (var rune in (Caption ?? fallback.Caption).EnumerateRunes())
        {
            if (clean.Length + rune.Utf16SequenceLength > MaxCaptionLength)
                break;
            if (!Rune.IsControl(rune) && rune.Value is not (0x2028 or 0x2029))
                clean.Append(rune);
        }
        return this with
        {
            Caption = clean.ToString(),
            Effect = Enum.IsDefined(Effect) ? Effect : fallback.Effect,
            Finger = Enum.IsDefined(Finger) ? Finger : fallback.Finger,
            Tint = Enum.IsDefined(Tint) ? Tint : fallback.Tint,
            DurationMs = Math.Clamp(DurationMs, 1000, 5000),
        };
    }
}

public sealed class StudioProfile
{
    public static IReadOnlyList<Gesture> Pads { get; } = Array.AsReadOnly(
        new[] { Gesture.Middle, Gesture.DoubleMiddle, Gesture.Like, Gesture.Peace, Gesture.Rock, Gesture.Dislike });

    public int Schema { get; init; } = 1;
    public bool Mirror { get; set; } = true;
    public bool Sound { get; set; }
    public bool ReducedMotion { get; set; }
    public bool Economy { get; set; }
    public int HoldMs { get; set; } = 300;
    public Dictionary<Gesture, Reaction> Reactions { get; init; } = Pads.ToDictionary(p => p, Reaction.Default);

    internal StudioProfile Validated()
    {
        if (Schema != 1)
            throw new InvalidDataException("Unknown settings version.");

        var result = new StudioProfile
        {
            Mirror = Mirror,
            Sound = Sound,
            ReducedMotion = ReducedMotion,
            Economy = Economy,
            HoldMs = HoldMs is 180 or 300 or 500 or 800 ? HoldMs : 300,
        };
        foreach (var pad in Pads)
        {
            if (Reactions?.TryGetValue(pad, out var reaction) == true && reaction is not null)
                result.Reactions[pad] = reaction.Validated(pad);
        }
        return result;
    }
}
