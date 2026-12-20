using Party.Core;
using static Party.Core.Gesture;

namespace Party.Tests;

[TestClass]
public sealed class HoldGateTests
{
    [TestMethod]
    public void OneReactionPerHoldWithOneOptionalUpgrade()
    {
        var gate = new HoldGate();
        List<Gesture> results = [];
        long now = 0;
        void Hold(Gesture pose, int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                var state = gate.Observe(pose, now, 300);
                Assert.IsTrue(state.Progress is >= 0 and <= 1);
                if (state.Fired != None)
                    results.Add(state.Fired);
                now += 50;
            }
        }

        Hold(Middle, 40);
        Hold(DoubleMiddle, 4);
        Hold(Middle, 2);
        Hold(DoubleMiddle, 16);
        Hold(Middle, 18);
        Hold(DoubleMiddle, 18);
        Hold(None, 10);
        Hold(DoubleMiddle, 60);
        Hold(Middle, 20);
        Hold(None, 18);
        Hold(Middle, 8);
        CollectionAssert.AreEqual(new[] { Middle, DoubleMiddle, DoubleMiddle, Middle }, results);
    }

    [TestMethod]
    public void ShortLossPausesEvidenceAndLongLossClearsIt()
    {
        var gate = new HoldGate();
        gate.Observe(Middle, 0, 300);
        gate.Observe(Middle, 200, 300);
        gate.Observe(None, 240, 300);
        Assert.AreEqual(2 / 3f, gate.Observe(Middle, 300, 300).Progress, 0.001);
        Assert.AreEqual(None, gate.Observe(Middle, 350, 300).Fired);
        Assert.AreEqual(Middle, gate.Observe(Middle, 400, 300).Fired);

        gate.Reset();
        gate.Observe(Middle, 0, 300);
        gate.Observe(Middle, 200, 300);
        gate.Observe(None, 280, 300);
        Assert.AreEqual(0, gate.Observe(Middle, 350, 300).Progress);
        Assert.AreEqual(None, gate.Observe(Middle, 500, 300).Fired);
    }

    [TestMethod]
    public void StallsAndRewindsCannotFinishAHold()
    {
        var gate = new HoldGate();
        gate.Observe(Rock, 90, 300);
        gate.Observe(Rock, 290, 300);
        Assert.AreEqual(0, gate.Observe(Rock, 540, 300).Progress);
        Assert.AreEqual(0, gate.Observe(Rock, 200, 300).Progress);
        Assert.AreEqual(0, gate.Observe(Peace, 320, 300).Progress);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => gate.Observe(Peace, 330, 0));
    }

    [TestMethod]
    public void ReleaseIsMeasuredBetweenObservations()
    {
        var gate = new HoldGate();
        gate.Observe(Like, 0, 180);
        Assert.AreEqual(Like, gate.Observe(Like, 180, 180).Fired);
        gate.Observe(None, 300, 180);
        gate.Observe(None, 500, 180);
        Assert.AreEqual(0, gate.Observe(Like, 560, 180).Progress);
        Assert.AreEqual(Like, gate.Observe(Like, 760, 180).Fired);
        Assert.AreEqual(None, gate.Observe(Dislike, 830, 180).Fired);
        Assert.AreEqual(None, gate.Observe(Dislike, 1010, 180).Fired);
        Assert.AreEqual(Dislike, gate.Observe(Dislike, 1120, 180).Fired);
    }
}
