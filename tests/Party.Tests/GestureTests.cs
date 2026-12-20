using System.IO;
using System.Numerics;
using System.Text.Json;
using Party.Core;

namespace Party.Tests;

[TestClass]
public sealed class GestureTests
{
    [TestMethod]
    public void LegacyLandmarksRetainTheirExpectedMeaning()
    {
        int total = 0;
        List<string> mismatches = [];
        foreach (string line in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "fixtures", "public-landmarks.jsonl")))
        {
            using var json = JsonDocument.Parse(line);
            var sample = json.RootElement;
            var expected = sample.GetProperty("source").GetString() == "victory" ? Gesture.Peace :
                sample.GetProperty("label").GetString() switch
                {
                    "thumbs_up" => Gesture.Like,
                    "thumbs_down" => Gesture.Dislike,
                    _ => Gesture.None,
                };
            float aspect = sample.GetProperty("aspectRatio").GetSingle();
            var worlds = sample.GetProperty("world");
            var actual = Gesture.None;
            for (int i = 0; i < worlds.GetArrayLength(); i++)
            {
                Vector3[] joints = worlds[i].EnumerateArray().Select(p => new Vector3(p.GetProperty("x").GetSingle(),
                    p.GetProperty("y").GetSingle(), p.GetProperty("z").GetSingle())).ToArray();
                Vector2[] pixels = sample.GetProperty("image")[i].EnumerateArray().Select(p =>
                    new Vector2(p.GetProperty("x").GetSingle() * aspect, p.GetProperty("y").GetSingle())).ToArray();
                actual = Gestures.Combine(actual, Gestures.Classify(joints, pixels));
                if (expected is Gesture.Like or Gesture.Dislike)
                {
                    pixels[8] = pixels[4]; // The silhouette of a pinch or grasp, not a raised thumb.
                    Assert.AreEqual(Gesture.None, Gestures.Classify(joints, pixels));
                }
            }
            if (actual != expected)
                mismatches.Add($"{sample.GetProperty("id")}: expected {expected}, got {actual}");
            total++;
        }
        Assert.AreEqual(120, total);
        Assert.IsEmpty(mismatches, string.Join(Environment.NewLine, mismatches));
    }

    [TestMethod]
    public void RefusesMalformedOrDegenerateFrames()
    {
        var joints = new Vector3[21];
        var pixels = new Vector2[21];
        Assert.AreEqual(Gesture.None, Gestures.Classify([], []));
        Assert.ThrowsExactly<ArgumentException>(() => new Hand(pixels.AsSpan(0, 20), joints));
        Assert.AreEqual(Gesture.None, Gestures.Classify(joints, pixels));
        joints[5] = Vector3.UnitX;
        joints[17] = Vector3.UnitY;
        Assert.AreEqual(Gesture.None, Gestures.Classify(joints, pixels));
        joints[3].Z = float.NaN;
        Assert.AreEqual(Gesture.None, Gestures.Classify(joints, pixels));
        pixels[12].Y = float.PositiveInfinity;
        Assert.AreEqual(Gesture.None, Gestures.Classify(joints, pixels));
    }

    [TestMethod]
    public void TwoHandsAreCombinedIndependentlyOfOrder()
    {
        foreach (var pose in StudioProfile.Pads)
        {
            Assert.AreEqual(pose, Gestures.Combine(pose, Gesture.None));
            Assert.AreEqual(pose, Gestures.Combine(Gesture.None, pose));
            foreach (var second in StudioProfile.Pads)
            {
                var expected = pose == second
                    ? pose == Gesture.Middle ? Gesture.DoubleMiddle : pose
                    : Gesture.None;
                Assert.AreEqual(expected, Gestures.Combine(pose, second));
            }
        }
    }
}
