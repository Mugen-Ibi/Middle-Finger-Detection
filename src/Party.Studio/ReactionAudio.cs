using System.IO;
using System.Media;
using Party.Core;

namespace Party.Studio;

internal sealed class ReactionAudio : IDisposable
{
    private readonly SoundPlayer player = new();
    private MemoryStream? current;

    public void Play(Gesture pose)
    {
        Stop();
        current = new MemoryStream(Generate(pose), writable: false);
        player.Stream = current;
        player.Load();
        player.Play();
    }

    public void Stop()
    {
        if (current is null)
            return;
        player.Stop();
        player.Stream = null;
        current.Dispose();
        current = null;
    }

    // Short original stings, with soft attack/release and conservative output level.
    internal static byte[] Generate(Gesture pose)
    {
        const int rate = 24000;
        int[] notes = pose switch
        {
            Gesture.Middle => [125, 105, 784],
            Gesture.DoubleMiddle => [147, 294, 440, 587, 880, 1175],
            Gesture.Like => [523, 659, 784],
            Gesture.Peace => [659, 988, 1319],
            Gesture.Rock => [220, 330, 440, 660],
            _ => [440, 392, 262],
        };
        int samples = notes.Length * rate / 12 + rate / 5;
        using var data = new MemoryStream();
        using var writer = new BinaryWriter(data);
        writer.Write("RIFF"u8);
        writer.Write(36 + 2 * samples);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(rate);
        writer.Write(rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(samples * 2);
        for (int i = 0; i < samples; i++)
        {
            double signal = 0;
            for (int n = 0; n < notes.Length; n++)
            {
                double t = (double)i / rate - n / 12d;
                if (t is < 0 or > 0.27)
                    continue;
                double envelope = Math.Min(1, t * 200) * Math.Exp(-20 * t) * Math.Min(1, (0.27 - t) * 100);
                double phase = Math.Tau * notes[n] * t;
                signal += envelope * (Math.Sin(phase) + Math.Sin(phase * 2) * 0.22);
            }
            writer.Write((short)(7900 * signal));
        }
        return data.ToArray();
    }

    public void Dispose()
    {
        Stop();
        player.Dispose();
    }
}
