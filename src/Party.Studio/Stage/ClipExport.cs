using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Party.Core;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage.Streams;

namespace Party.Studio.Stage;

/// <summary>The MP4 includes the video. APNG encodes only the tracked effects on transparent pixels.</summary>
internal static class ClipExport
{
    private const int Width = ClipSequence.Width;
    private const int Height = ClipSequence.Height;
    private const int Pitch = Width * 4;

    public static Task SaveAsync(ClipSequence clip, string path, bool transparent, IProgress<int> progress,
        CancellationToken token) => ExportWorker.RunAsync(async () =>
    {
        var surface = new RenderTargetBitmap(Width, Height, 72, 72, PixelFormats.Pbgra32);
        var footage = transparent ? null : new ClipBuffer();

        void Draw(int index)
        {
            token.ThrowIfCancellationRequested();
            ExportWorker.Render(surface, clip.At(index, footage), transparent ? DisplayMode.Transparent : DisplayMode.Studio);
        }

        if (transparent)
        {
            AtomicFile.Write(path, stream =>
            {
                using var png = new AnimatedPng(stream, Width, Height, clip.Count);
                Draw(clip.Poster);
                png.WritePoster(surface);
                for (int i = 0; i < clip.Count; i++)
                {
                    Draw(i);
                    png.WriteFrame(surface, ClipSequence.FrameRate);
                    progress.Report((i + 1) * 100 / clip.Count);
                }
                png.Finish();
            }, token);
        }
        else
        {
            var topDown = new byte[Pitch * Height];
            byte[] Render(int index)
            {
                Draw(index);
                surface.CopyPixels(topDown, Pitch, 0);
                // The Windows uncompressed RGB stream uses bottom-up scanlines.
                // Each sample owns its array until Media Foundation has consumed it.
                byte[] result = GC.AllocateUninitializedArray<byte>(topDown.Length);
                for (int y = 0; y < Height; ++y)
                    System.Buffer.BlockCopy(topDown, y * Pitch, result, (Height - y - 1) * Pitch, Pitch);
                progress.Report((index + 1) * 100 / clip.Count);
                return result;
            }

            try
            {
                await EncodeMp4Async(path, clip.Count, Render, token);
            }
            finally
            {
                Array.Clear(topDown);
            }
        }
    }, token);

    private static async Task EncodeMp4Async(string path, int frames, Func<int, byte[]> render, CancellationToken token)
    {
        var profile = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD720p);
        profile.Audio = null;
        profile.Video.Width = Width;
        profile.Video.Height = Height;
        profile.Video.Bitrate = 5_500_000;
        profile.Video.FrameRate.Numerator = ClipSequence.FrameRate;
        profile.Video.FrameRate.Denominator = 1;
        var properties = VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Bgra8, Width, Height);
        properties.FrameRate.Numerator = ClipSequence.FrameRate;
        properties.FrameRate.Denominator = 1;
        var source = new MediaStreamSource(new VideoStreamDescriptor(properties))
        {
            CanSeek = false,
            BufferTime = TimeSpan.Zero,
            Duration = ClipSequence.Time(frames),
        };
        var dispatcher = Dispatcher.CurrentDispatcher;
        int next = 0;
        Exception? failure = null;
        void Request(MediaStreamSource sender, MediaStreamSourceSampleRequestedEventArgs args)
        {
            try
            {
                if (token.IsCancellationRequested || failure is not null || next >= frames)
                {
                    args.Request.Sample = null;
                    return;
                }
                int index = next++;
                var pixels = dispatcher.Invoke(() => render(index));
                var time = ClipSequence.Time(index);
                var sample = MediaStreamSample.CreateFromBuffer(pixels.AsBuffer(), time);
                sample.Duration = ClipSequence.Time(index + 1) - time;
                args.Request.Sample = sample;
            }
            catch (Exception error)
            {
                failure = error;
                sender.NotifyError(MediaStreamSourceErrorStatus.Other);
            }
        }

        source.Starting += static (_, args) => args.Request.SetActualStartPosition(TimeSpan.Zero);
        source.SampleRequested += Request;
        try
        {
            var transcoder = new MediaTranscoder();
            using var memory = new InMemoryRandomAccessStream();
            var prepare = await transcoder.PrepareMediaStreamSourceTranscodeAsync(source, memory, profile).AsTask(token);
            if (!prepare.CanTranscode)
                throw new NotSupportedException($"H.264 encoder unavailable ({prepare.FailureReason}).");
            await prepare.TranscodeAsync().AsTask(token);
            token.ThrowIfCancellationRequested();
            if (failure is not null || next != frames || memory.Size < 100)
                throw new InvalidDataException("Incomplete video.", failure);
            memory.Seek(0);
            using var output = memory.AsStreamForRead();
            AtomicFile.Write(path, stream => output.CopyTo(stream), token);
        }
        finally
        {
            source.SampleRequested -= Request;
        }
    }
}
