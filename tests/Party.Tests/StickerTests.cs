using System.Buffers.Binary;
using System.IO;
using System.IO.Hashing;
using System.Text;
using System.Windows.Media.Imaging;
using Party.Core;
using Party.Studio.Capture;
using Party.Studio.Stage;

namespace Party.Tests;

[TestClass]
public sealed class StickerTests
{
    private static readonly string[] Prefix = ["IHDR", "sRGB", "acTL", "IDAT", "fcTL", "fdAT"];
    public required TestContext TestContext { get; set; }

    [STATestMethod]
    public async Task FullAnimationHasPosterTimingAndIndependentFrames()
    {
        var folder = Environment.GetEnvironmentVariable("MFD_RENDER_DIR");
        if (folder is not null)
            Directory.CreateDirectory(folder);
        string path = folder is null ? Path.GetTempFileName() : Path.Combine(folder, "Double-loop.png");
        const Gesture pose = Gesture.DoubleMiddle;
        try
        {
            await new Sticker(pose, Reaction.Default(pose)).SaveAsync(path, true, new Progress<int>(),
                TestContext.CancellationToken);
            var data = File.ReadAllBytes(path);
            TestContext.WriteLine($"Animation length {data.Length} bytes");
            VerifyAnimation(data, 72);
        }
        finally
        {
            if (folder is null)
                File.Delete(path);
        }
    }

    [TestMethod]
    public async Task OnlyExplicitPhotoCompositionContainsPhotograph()
    {
        var photo = await Photo.ReadAsync(Path.Combine(AppContext.BaseDirectory, "fixtures", "middle_back.jpg"),
            TestContext.CancellationToken);
        var tips = new StageScene { Photo = photo }.PhotoTips;
        var overlay = new Sticker(photo.Pose, Reaction.Default(photo.Pose), false, tips, SelectedTime: 410);
        var path = Path.GetTempFileName();
        try
        {
            async Task<byte[]> Render(Sticker sticker)
            {
                await sticker.SaveAsync(path, false, new Progress<int>(), TestContext.CancellationToken);
                using var stream = File.OpenRead(path);
                var bitmap = new PngBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
                var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
                bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
                return pixels;
            }

            byte[] clear = await Render(overlay);
            byte[] photoPixels = await Render(overlay with { Backdrop = photo });
            byte[] noFlame = await Render(overlay with { Reaction = overlay.Reaction with { Finger = FingerStyle.None } });
            byte[] otherTime = await Render(overlay with { SelectedTime = 1450 });
            int transparent = 0, changed = 0;
            for (int i = 0; i < clear.Length; i += 4)
            {
                if (clear[i + 3] == 0)
                    transparent++;
                if (clear[i + 3] != noFlame[i + 3])
                    changed++;
                if (photoPixels[i + 3] != 255)
                    Assert.Fail($"Photo is transparent at pixel {i / 4}");
            }
            Assert.IsGreaterThan(750000, transparent);
            Assert.IsGreaterThan(200, changed);
            Assert.IsFalse(clear.AsSpan().SequenceEqual(otherTime));

            // Manually moving a flame on a recognized photo must override the detected position.
            var moved = overlay with
            {
                Backdrop = photo,
                Anchors = new Fingers(new Finger(new(310, 400), new(310, 245))),
            };
            byte[] withFire = await Render(moved);
            byte[] withoutFire = await Render(moved with { Reaction = moved.Reaction with { Finger = FingerStyle.None } });
            int local = 0;
            for (int y = 165; y < 430; y++)
                for (int x = 350; x < 580; x++)
                {
                    int offset = (y * 1920 + x) * 4;
                    if (!withFire.AsSpan(offset, 4).SequenceEqual(withoutFire.AsSpan(offset, 4)))
                        local++;
                }
            Assert.IsGreaterThan(3000, local);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public async Task CancelLeavesPreviousExportAlone()
    {
        string path = Path.GetTempFileName();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        try
        {
            File.WriteAllText(path, "original");
            var progress = new Interrupt(stop);
            var sticker = new Sticker(Gesture.Middle, Reaction.Default(Gesture.Middle));
            await Assert.ThrowsAsync<OperationCanceledException>(() => sticker.SaveAsync(path, true, progress, stop.Token));
            Assert.AreEqual("original", File.ReadAllText(path));
            Assert.IsTrue(progress.Called);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private sealed class Interrupt(CancellationTokenSource stop) : IProgress<int>
    {
        public bool Called { get; private set; }
        public void Report(int value)
        {
            Called = true;
            stop.Cancel();
        }
    }

    private static void VerifyAnimation(ReadOnlySpan<byte> data, int expected)
    {
        Assert.IsTrue(data[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }));
        int sequence = 0, frames = 0, headers = 0;
        HashSet<uint> unique = [];
        var names = new List<string>();
        data = data[8..];
        while (!data.IsEmpty)
        {
            int size = BinaryPrimitives.ReadInt32BigEndian(data);
            var name = Encoding.ASCII.GetString(data.Slice(4, 4));
            names.Add(name);
            var contents = data.Slice(8, size);
            Assert.AreEqual(Crc32.HashToUInt32(data.Slice(4, size + 4)),
                BinaryPrimitives.ReadUInt32BigEndian(data[(8 + size)..]));
            if (name is "fdAT" or "fcTL")
                Assert.AreEqual(sequence++, BinaryPrimitives.ReadInt32BigEndian(contents));
            if (name == "acTL")
                Assert.AreEqual(expected, BinaryPrimitives.ReadInt32BigEndian(contents));
            if (name == "fcTL")
            {
                headers++;
                Assert.AreEqual(960, BinaryPrimitives.ReadInt32BigEndian(contents[4..]));
                Assert.AreEqual(540, BinaryPrimitives.ReadInt32BigEndian(contents[8..]));
                Assert.AreEqual(1, BinaryPrimitives.ReadUInt16BigEndian(contents[20..]));
                Assert.AreEqual(24, BinaryPrimitives.ReadUInt16BigEndian(contents[22..]));
                Assert.AreEqual((byte)0, contents[25]);
            }
            if (name == "fdAT")
            {
                frames++;
                unique.Add(Crc32.HashToUInt32(contents[4..]));
            }
            data = data[(size + 12)..];
        }
        CollectionAssert.AreEqual(Prefix, names.Take(Prefix.Length).ToArray());
        Assert.AreEqual("IEND", names[^1]);
        Assert.AreEqual(expected, frames);
        Assert.AreEqual(expected, headers);
        Assert.AreEqual(expected, unique.Count);
    }
}
