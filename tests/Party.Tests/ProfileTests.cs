using System.IO;
using Party.Core;

namespace Party.Tests;

[TestClass]
public sealed class ProfileTests
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("MiddleFinger-");
    private string FileName => Path.Combine(directory.FullName, "studio.json");

    [TestCleanup]
    public void Cleanup()
    {
        foreach (var file in directory.GetFiles())
            file.Delete();
        directory.Delete();
    }

    [TestMethod]
    public void RoundTripPreservesSettingsAndNeverPersistsDeviceNames()
    {
        var store = new ProfileStore(FileName);
        var profile = store.Read();
        Assert.IsFalse(File.Exists(FileName));
        Assert.IsFalse(profile.Sound);
        Assert.AreEqual(6, profile.Reactions.Count);
        profile.Economy = true;
        profile.HoldMs = 800;
        profile.Reactions[Gesture.Middle] = new(false, "推し 🐈", Effect.Hearts, FingerStyle.Heart, Tint.Violet, 4500);
        store.Write(profile);
        profile.Mirror = false;
        store.Write(profile);

        var copy = store.Read();
        Assert.IsTrue(copy.Economy);
        Assert.IsFalse(copy.Mirror);
        Assert.AreEqual(800, copy.HoldMs);
        foreach (Gesture pose in StudioProfile.Pads)
            Assert.AreEqual(profile.Reactions[pose], copy.Reactions[pose]);
        Assert.HasCount(1, directory.GetFiles());
        Assert.DoesNotContain("camera", File.ReadAllText(FileName), StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public void MalformedDataIsRetainedBesideNewPreferences()
    {
        File.WriteAllText(FileName, "{ broken");
        var store = new ProfileStore(FileName);
        var defaults = store.Read();
        Assert.IsTrue(store.Recovered);
        Assert.IsFalse(File.Exists(FileName));
        Assert.AreEqual("{ broken", File.ReadAllText(directory.GetFiles("*.bak").Single().FullName));
        store.Write(defaults);
        Assert.AreEqual(300, store.Read().HoldMs);
        Assert.IsFalse(store.Recovered);
    }

    [TestMethod]
    public void InvalidEntriesAreBoundedAndMissingPadsRestored()
    {
        var store = new ProfileStore(FileName);
        File.WriteAllText(FileName, """
            {"HoldMs":-200,"Reactions":{"Middle":{"Caption":"0123456789012345678901234567890😋","Effect":-1,
              "Tint":512,"Finger":-5,"DurationMs":999999},"Rock":null,"Peace":{"Caption":"Hi\n\t👍"}}}
            """);
        var profile = store.Read();
        var middle = profile.Reactions[Gesture.Middle];
        Assert.AreEqual(300, profile.HoldMs);
        Assert.AreEqual(6, profile.Reactions.Count);
        Assert.AreEqual(31, middle.Caption.Length);
        Assert.AreEqual(Effect.Impact, middle.Effect);
        Assert.AreEqual(FingerStyle.Fire, middle.Finger);
        Assert.AreEqual(Tint.Amber, middle.Tint);
        Assert.AreEqual(5000, middle.DurationMs);
        Assert.AreEqual("Hi👍", profile.Reactions[Gesture.Peace].Caption);
        Assert.AreEqual(Reaction.Default(Gesture.Rock), profile.Reactions[Gesture.Rock]);
        Assert.AreEqual(Reaction.Default(Gesture.DoubleMiddle), profile.Reactions[Gesture.DoubleMiddle]);
    }

    [TestMethod]
    public void DoesNotUpgradeUnknownOrOversizeFiles()
    {
        var store = new ProfileStore(FileName);
        foreach (string input in new[] { "{\"Schema\":42}", new string(' ', 65537) })
        {
            File.WriteAllText(FileName, input);
            Assert.ThrowsExactly<InvalidDataException>(() => store.Read());
            Assert.AreEqual(input, File.ReadAllText(FileName));
            Assert.IsFalse(store.Recovered);
        }
    }

    [TestMethod]
    public void FailedWriterPreservesPreviousContentWithoutLeavingPartials()
    {
        File.WriteAllText(FileName, "original");
        Assert.ThrowsExactly<IOException>(() => AtomicFile.Write(FileName, output =>
        {
            output.Write("partial data"u8);
            throw new IOException();
        }));
        Assert.AreEqual("original", File.ReadAllText(FileName));
        Assert.HasCount(1, directory.GetFiles());
    }
}
