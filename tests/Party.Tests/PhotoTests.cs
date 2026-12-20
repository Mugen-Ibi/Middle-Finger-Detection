using System.IO;
using Party.Core;
using Party.Studio.Capture;
using Party.Studio.Stage;

namespace Party.Tests;

[TestClass]
public sealed class PhotoTests
{
    public required TestContext TestContext { get; set; }

    [TestMethod]
    public async Task ClassifiesUprightAndExifRotatedPhotos()
    {
        foreach (var (name, pose) in new[] { ("middle_back", Gesture.Middle), ("middle_palm", Gesture.Middle),
            ("victory", Gesture.Peace), ("fist", Gesture.None), ("pointing_up", Gesture.None), ("rock", Gesture.Rock),
            ("right_hands", Gesture.None), ("thumb_up", Gesture.Like), ("middle_close", Gesture.Middle) })
        {
            var photo = await Photo.ReadAsync(Path.Combine(AppContext.BaseDirectory, "fixtures", name + ".jpg"),
                TestContext.CancellationToken);
            TestContext.WriteLine($"{name} {photo.Image.PixelWidth}×{photo.Image.PixelHeight} {photo.Pose}");
            Assert.IsTrue(photo.Image.IsFrozen);
            Assert.IsLessThanOrEqualTo(1280, Math.Max(photo.Image.PixelWidth, photo.Image.PixelHeight));
            Assert.AreEqual(pose, photo.Pose);
            if (name == "middle_palm")
            {
                var scene = new StageScene { Photo = photo };
                Assert.IsNotNull(scene.PhotoTips.Left);
                var finger = scene.PhotoTips.Left.Value;
                Assert.IsLessThan(finger.Base.Y, finger.Tip.Y);
            }
        }
    }

    [TestMethod]
    public async Task RejectsRemotePathsDevicesAndStreamsBeforeOpening()
    {
        foreach (var path in new[] { @"\\server\photo\hand.png", @"\\?\UNC\server\photo.jpg",
            @"\\.\pipe\input", @"C:\photo.png:stream.png" })
            await Assert.ThrowsExactlyAsync<InvalidDataException>(() => Photo.ReadAsync(path, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task RejectsUnsupportedAndOversizedData()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "<xml>not an image</xml>");
            await Assert.ThrowsExactlyAsync<InvalidDataException>(() => Photo.ReadAsync(path, TestContext.CancellationToken));
            using (var file = File.OpenWrite(path))
                file.SetLength(32 * 1024 * 1024 + 1);
            await Assert.ThrowsExactlyAsync<InvalidDataException>(() => Photo.ReadAsync(path, TestContext.CancellationToken));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
