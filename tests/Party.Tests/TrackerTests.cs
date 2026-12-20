using System.Diagnostics;
using Party.Core;
using Party.Vision;

namespace Party.Tests;

[TestClass]
public sealed class TrackerTests
{
    public required TestContext TestContext { get; set; }

    [TestMethod]
    public void RejectsIncompleteFramesAndUseAfterDisposal()
    {
        using var tracker = new HandTracker();
        Assert.ThrowsExactly<ArgumentException>(() => tracker.Process([], 640, 480));
        Assert.ThrowsExactly<ArgumentException>(() => tracker.Process(new byte[16], 2, 1));
        Assert.ThrowsExactly<ArgumentException>(() => tracker.Process([], int.MaxValue, int.MaxValue));
        Assert.IsTrue(tracker.CheckModels());
        tracker.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => tracker.Process(new byte[16], 2, 2));
        Assert.ThrowsExactly<ObjectDisposedException>(() => tracker.CheckModels());
    }

    [STATestMethod]
    public void SaturatedStageLightsDoNotModifyTheOriginal()
    {
        var photo = Fixtures.Draw(Fixtures.Load("middle_back"));
        using var tracker = new HandTracker();
        for (int channel = 0; channel < 3; channel++)
        {
            byte[] input = new byte[photo.Length];
            for (int i = 0; i < input.Length; i += 4)
            {
                input[i + channel] = photo[i + 1];
                input[i + 3] = 255;
            }
            var original = input.ToArray();
            tracker.Reset();
            HandFrame frame = default;
            for (int i = 0; i < 8; i++)
                frame = tracker.Process(input, Fixtures.Size, Fixtures.Size);
            Assert.AreEqual(Gesture.Middle, frame.Pose);
            Assert.IsTrue(input.AsSpan().SequenceEqual(original));
        }
    }

    [STATestMethod]
    public void CloseUpsNeedClearEvidenceAndLoseTrackingOnEmptyFrames()
    {
        using var tracker = new HandTracker();
        var gate = new HoldGate();
        foreach (var file in new[] { "middle_close", "fist", "pointing_up", "victory", "thumb_up", "right_hands", "rock" })
        {
            var image = Fixtures.Load(file);
            foreach (bool mirror in new[] { false, true })
                foreach (double brightness in new[] { 0.75, 1, 1.25 })
                {
                    var pixels = Fixtures.Draw(image, scale: file == "middle_close" ? 1 : 1.45, mirror: mirror, brightness: brightness);
                    tracker.Reset();
                    gate.Reset();
                    int events = 0;
                    var observed = new List<Gesture>();
                    for (int i = 0; i < 14; i++)
                    {
                        var pose = tracker.Process(pixels, Fixtures.Size, Fixtures.Size).Pose;
                        observed.Add(pose);
                        if (gate.Observe(pose, i * 50, 300).Fired is Gesture.Middle or Gesture.DoubleMiddle)
                            events++;
                    }
                    Assert.AreEqual(file == "middle_close" ? 1 : 0, events,
                        $"{file} {mirror} {brightness} {string.Join(' ', observed)}");
                    Array.Fill(pixels, (byte)127);
                    Assert.AreEqual(0, tracker.Process(pixels, Fixtures.Size, Fixtures.Size).Count);
                }
        }
    }

    [STATestMethod]
    public void MovingHandsUpgradeOnceThenRearmAfterLeaving()
    {
        const int width = 960, height = 540;
        using var tracker = new HandTracker();
        var gate = new HoldGate();
        var blank = new byte[width * height * 4];
        var failures = new List<string>();
        foreach (var (file, angle) in new[] { ("middle_back", 0), ("middle_palm", 90) })
        {
            var image = Fixtures.Load(file);
            foreach (int fps in new[] { 10, 15, 30 })
                foreach (bool mirror in new[] { false, true })
                {
                    tracker.Reset();
                    gate.Reset();
                    List<(Gesture Gesture, long At)> events = [];
                    int tracked = 0, expected = 0;
                    for (int i = 0; i < fps * 5.5; i++)
                    {
                        double t = (double)i / fps;
                        bool pair = t is >= 1.5 and < 3.4;
                        bool empty = t is >= 3.4 and < 4.1;
                        double left = 0.27 + 0.08 * Math.Sin(t * 3);
                        double x = pair ? left * 2 : (t < 4.1 ? left : 1 - left);
                        double y = 0.49 + 0.09 * Math.Cos(t * 4);
                        double size = 0.46 + 0.05 * Math.Sin(t * 3.7);
                        var pixels = empty ? blank : Fixtures.Draw(image, angle + 14 * Math.Sin(t * 4.1), mirror,
                            0.93 + 0.18 * Math.Cos(t * 2), pair, width, height, size, x, y);
                        var frame = tracker.Process(pixels, width, height);
                        if (!empty)
                        {
                            expected++;
                            if (frame.Pose == (pair ? Gesture.DoubleMiddle : Gesture.Middle))
                                tracked++;
                        }
                        var at = (long)Math.Round(t * 1000);
                        var fire = gate.Observe(frame.Pose, at, 300).Fired;
                        if (fire != Gesture.None)
                            events.Add((fire, at));
                    }
                    string report = $"{file} {fps}fps mirror={mirror} {tracked}/{expected}: {string.Join(", ", events)}";
                    TestContext.WriteLine(report);
                    if (events is not [(Gesture.Middle, < 1500), (Gesture.DoubleMiddle, >= 1500 and < 3400),
                        (Gesture.Middle, >= 4100)] || tracked < expected * 0.8)
                        failures.Add(report);
                }
        }
        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    [STATestMethod]
    public void FindsMiddleFingersAcrossAWidescreenFrame()
    {
        const int width = 960, height = 540;
        double[] singlePositions = [0.16, 0.28, 0.4, 0.5, 0.6, 0.72, 0.84];
        double[] pairPositions = [0.30, 0.50, 0.70];
        using var tracker = new HandTracker();
        var gate = new HoldGate();
        var failures = new List<string>();
        int total = 0;
        foreach (var (file, angle) in new[] { ("middle_back", 0), ("middle_palm", 90) })
        {
            var image = Fixtures.Load(file);
            foreach (bool pair in new[] { false, true })
                foreach (double scale in new[] { 0.25, 0.4, 0.55 })
                    foreach (double y in new[] { 0.32, 0.5, 0.68 })
                        foreach (double x in pair ? pairPositions : singlePositions)
                        {
                            tracker.Reset();
                            gate.Reset();
                            var pixels = Fixtures.Draw(image, angle, pair: pair, width: width, height: height, scale: scale, x: x, y: y);
                            List<Gesture> events = [];
                            for (int i = 0; i < 18; i++)
                            {
                                var frame = tracker.Process(pixels, width, height);
                                var fired = gate.Observe(frame.Pose, i * 50, 300).Fired;
                                if (fired != Gesture.None)
                                    events.Add(fired);
                            }
                            total++;
                            var expected = pair ? Gesture.DoubleMiddle : Gesture.Middle;
                            if (events.Count != 1 || events[0] != expected)
                                failures.Add($"{file} expected {expected}, scale {scale} at {x}, {y}: [{string.Join(',', events)}]");
                        }
        }
        TestContext.WriteLine($"Across the stage {total - failures.Count}/{total}");
        Assert.AreEqual(180, total);
        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    [STATestMethod]
    public void EvaluatesTransformedPhotographs()
    {
        (string Name, int Upright, bool Pair, Gesture Expected)[] scenes =
        [
            ("middle_back", 0, false, Gesture.Middle),
            ("middle_palm", 90, false, Gesture.Middle),
            ("middle_back", 0, true, Gesture.DoubleMiddle),
            ("middle_palm", 90, true, Gesture.DoubleMiddle),
            ("thumb_up", 0, false, Gesture.Like),
            ("thumb_up", 180, false, Gesture.Dislike),
            ("thumb_up", 90, false, Gesture.None),
            ("thumb_up", 270, false, Gesture.None),
            ("victory", 0, false, Gesture.Peace),
            ("rock", 0, false, Gesture.Rock),
            ("pointing_up", 0, false, Gesture.None),
            ("right_hands", 0, false, Gesture.None),
            ("fist", 0, false, Gesture.None),
        ];
        using var tracker = new HandTracker();
        var gate = new HoldGate();
        int hits = 0, total = 0, falseTriggers = 0;
        foreach (var scene in scenes)
        {
            int correct = 0;
            var image = Fixtures.Load(scene.Name);
            int width = scene.Pair ? 960 : Fixtures.Size;
            foreach (int angle in new[] { -20, 0, 20 })
                foreach (bool mirror in new[] { true, false })
                    foreach (double light in new[] { 0.7, 1.0, 1.3 })
                    {
                        var pixels = Fixtures.Draw(image, scene.Upright + angle, mirror, light, scene.Pair, width);
                        tracker.Reset();
                        gate.Reset();
                        List<Gesture> events = [];
                        List<Gesture> poses = [];
                        for (int i = 0; i < 14; i++)
                        {
                            var frame = tracker.Process(pixels, width, Fixtures.Size);
                            poses.Add(frame.Pose);
                            Gesture fired = gate.Observe(frame.Pose, i * 50, 300).Fired;
                            if (fired != Gesture.None)
                                events.Add(fired);
                        }
                        total++;
                        if (scene.Expected == Gesture.None ? events.Count == 0 : events.Count == 1 && events[0] == scene.Expected)
                        {
                            hits++;
                            correct++;
                        }
                        else
                        {
                            if (events.Count != 0)
                                falseTriggers++;
                            TestContext.WriteLine($"{scene.Name} {scene.Upright + angle}° mirror={mirror} exposure={light} " +
                                $"events={string.Join(',', events)} frames={string.Join(',', poses)}");
                        }
                    }
            TestContext.WriteLine($"{scene.Name} {scene.Upright}° {scene.Expected} {correct}/18");
        }
        TestContext.WriteLine($"All {hits}/{total}, incorrect triggers {falseTriggers}");
        Assert.AreEqual(0, falseTriggers);
        Assert.AreEqual(total, hits);
    }

    [STATestMethod]
    public void TracksKnownHands()
    {
        (string File, int Angle, bool Pair, Gesture Expected)[] scenes =
        [
            ("middle_back", 0, false, Gesture.Middle),
            ("middle_palm", 90, false, Gesture.Middle),
            ("middle_palm", 0, false, Gesture.Middle),
            ("middle_palm", 90, true, Gesture.DoubleMiddle),
            ("middle_back", 0, true, Gesture.DoubleMiddle),
            ("thumb_up", 0, false, Gesture.Like),
            ("thumb_up", 180, false, Gesture.Dislike),
            ("victory", 0, false, Gesture.Peace),
            ("rock", 0, false, Gesture.Rock),
            ("fist", 0, false, Gesture.None),
            ("pointing_up", 0, false, Gesture.None),
            ("right_hands", 0, false, Gesture.None),
        ];
        using var tracker = new HandTracker();
        List<string> failures = [];
        foreach (var scene in scenes)
        {
            int width = scene.Pair ? 960 : Fixtures.Size;
            var pixels = Fixtures.Draw(Fixtures.Load(scene.File), scene.Angle, pair: scene.Pair, width: width);
            tracker.Reset();
            var watch = Stopwatch.StartNew();
            var frames = Enumerable.Range(0, 20).Select(_ => tracker.Process(pixels, width, Fixtures.Size)).ToArray();
            int hands = scene.Pair || scene.File == "right_hands" ? 2 : 1;
            var hits = frames.Count(f => f.Pose == scene.Expected && f.Count == hands);
            string report = $"{scene.File} {scene.Angle}° {scene.Expected} {hits}/{frames.Length} " +
                $"{watch.Elapsed.TotalMilliseconds / frames.Length:F2}ms " +
                string.Join(" ", frames.GroupBy(f => (f.Count, f.Pose)).Select(g => $"{g.Key}×{g.Count()}"));
            TestContext.WriteLine(report);
            if (hits < 17)
                failures.Add(report);
        }
        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }
}
