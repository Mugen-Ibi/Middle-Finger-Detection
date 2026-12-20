using Party.Core;

namespace Party.Studio.Controls;

internal static class Labels
{
    public static string Name(this Gesture pose) => pose switch
    {
        Gesture.Middle => "中指",
        Gesture.DoubleMiddle => "両手の中指",
        Gesture.Like => "いいね",
        Gesture.Dislike => "ブー",
        Gesture.Peace => "ピース",
        Gesture.Rock => "ロック",
        _ => "待機中",
    };

    public static string Guide(this Gesture pose) => pose switch
    {
        Gesture.Middle => "片手の中指だけを立てる",
        Gesture.DoubleMiddle => "両手の中指を同時に立てる",
        Gesture.Like => "親指だけを上に向ける",
        Gesture.Dislike => "親指だけを下に向ける",
        Gesture.Peace => "人差し指と中指を伸ばす",
        Gesture.Rock => "人差し指と小指を伸ばす",
        _ => "",
    };

    public static string Name(this Effect effect) => effect switch
    {
        Effect.Impact => "インパクト",
        Effect.Fire => "フレア",
        Effect.Confetti => "紙吹雪",
        Effect.Stars => "スター",
        Effect.Hearts => "ハート",
        Effect.Bubbles => "バブル",
        _ => "",
    };

    public static string Name(this FingerStyle style) => style switch
    {
        FingerStyle.Fire => "炎",
        FingerStyle.Lightning => "放電",
        FingerStyle.Tape => "黒帯",
        FingerStyle.Heart => "ハート",
        FingerStyle.Star => "スター",
        FingerStyle.Laser => "レーザー",
        FingerStyle.Fireworks => "花火",
        _ => "なし",
    };

    public static string Name(this Tint tint) => tint switch
    {
        Tint.Coral => "オレンジ",
        Tint.Pink => "ピンク",
        Tint.Violet => "パープル",
        Tint.Sky => "スカイ",
        Tint.Mint => "ミント",
        Tint.White => "ホワイト",
        _ => "イエロー",
    };
}
