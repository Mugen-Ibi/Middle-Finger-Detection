using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Party.Core;
using Party.Studio;

namespace Party.Tests;

[TestClass]
public sealed class AudioTests
{
    [TestMethod]
    public void SixDistinctPcmStingsBeginAndEndInSilence()
    {
        List<byte[]> clips = [];
        foreach (var pose in StudioProfile.Pads)
        {
            byte[] wav = ReactionAudio.Generate(pose);
            Assert.IsTrue(wav.AsSpan(0, 4).SequenceEqual("RIFF"u8));
            Assert.IsTrue(wav.AsSpan(8, 8).SequenceEqual("WAVEfmt "u8));
            Assert.IsTrue(wav.AsSpan(36, 4).SequenceEqual("data"u8));
            Assert.AreEqual(wav.Length - 8, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(4)));
            Assert.AreEqual(wav.Length - 44, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(40)));
            Assert.AreEqual(24000, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(24)));
            Assert.AreEqual(1, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(22)));
            Assert.AreEqual(16, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(34)));
            var samples = MemoryMarshal.Cast<byte, short>(wav.AsSpan(44));
            Assert.AreEqual(0, samples[0]);
            Assert.AreEqual(0, samples[^1]);
            int peak = 0;
            foreach (short value in samples)
                peak = Math.Max(peak, Math.Abs((int)value));
            Assert.IsTrue(peak is > 4000 and < 16000);
            Assert.IsFalse(clips.Exists(other => wav.AsSpan().SequenceEqual(other)));
            clips.Add(wav);
        }
        Assert.HasCount(6, clips);
    }
}
