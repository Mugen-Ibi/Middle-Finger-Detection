using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Party.Core;
using Party.Studio.Stage;
using Party.Vision;
using Windows.Graphics.Imaging;
using Windows.Media.Editing;
using Windows.Storage;
using Windows.Storage.Streams;
using Decoder = Windows.Graphics.Imaging.BitmapDecoder;

namespace Party.Studio.Capture;

/// <summary>Windows decodes only the selected interval. No audio player or temporary video files.</summary>
internal sealed class ClipSource
{
    private readonly MediaComposition composition;
    private readonly int width;
    private readonly int height;

    private ClipSource(string path, MediaComposition composition)
    {
        Path = path;
        this.composition = composition;
        Duration = composition.Duration;
        // The composition applies e.g. a phone camera's 90-degree rotation metadata.
        var output = composition.CreateDefaultEncodingProfile().Video;
        if (output is null || output.Width is < 16 or > 4096 || output.Height is < 16 or > 4096 ||
            (long)output.Width * output.Height > 4096 * 2160 ||
            Duration < TimeSpan.FromMilliseconds(990) || Duration > TimeSpan.FromMinutes(10))
            throw new InvalidDataException("Unsupported video dimensions or duration.");
        double scale = Math.Min(1, Math.Min((double)ClipSequence.Width / output.Width, (double)ClipSequence.Height / output.Height));
        width = 2 * Math.Max(1, (int)Math.Round(output.Width * scale / 2));
        height = 2 * Math.Max(1, (int)Math.Round(output.Height * scale / 2));
    }

    public string Path { get; }
    public TimeSpan Duration { get; }

    public static async Task<ClipSource> OpenAsync(string path, CancellationToken token)
    {
        string fullPath = LocalMedia.PathForRead(path);
        token.ThrowIfCancellationRequested();
        await using var file = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length is < 16 or > 512L * 1024 * 1024)
            throw new InvalidDataException("Unsupported video file size.");
        byte[] header = new byte[12];
        await file.ReadExactlyAsync(header, token);
        if (!header.AsSpan(4, 4).SequenceEqual("ftyp"u8))
            throw new InvalidDataException("Expected an MP4 container.");

        var storage = await StorageFile.GetFileFromPathAsync(fullPath).AsTask(token);
        var clip = await MediaClip.CreateFromFileAsync(storage).AsTask(token);
        var movie = new MediaComposition();
        movie.Clips.Add(clip);
        return new ClipSource(fullPath, movie);
    }

    public async Task<Photo> PreviewAsync(TimeSpan start, CancellationToken token)
    {
        using var thumb = await composition.GetThumbnailAsync(start, width, height,
            VideoFramePrecision.NearestFrame).AsTask(token);
        return await DecodeAsync(thumb, new byte[width * height * 4], token);
    }

    public async Task<ClipSequence> AnalyzeAsync(TimeSpan start, int frames, StudioProfile profile,
        IProgress<int> progress, CancellationToken token)
    {
        if (frames is < 1 or > ClipSequence.MaxSeconds * ClipSequence.FrameRate)
            throw new ArgumentOutOfRangeException(nameof(frames));
        if (start < TimeSpan.Zero || start + ClipSequence.Time(frames - 1) >= Duration)
            throw new ArgumentOutOfRangeException(nameof(start));

        var sequence = new ClipSequence(profile);
        using var tracker = new HandTracker();
        var pixels = new byte[width * height * 4];
        try
        {
            const int batch = 8;
            for (int first = 0; first < frames; first += batch)
            {
                token.ThrowIfCancellationRequested();
                var times = Enumerable.Range(first, Math.Min(batch, frames - first))
                    .Select(i => start + ClipSequence.Time(i)).ToArray();
                var items = await composition.GetThumbnailsAsync(times, width, height, VideoFramePrecision.NearestFrame)
                    .AsTask(token);
                try
                {
                    if (items.Count != times.Length)
                        throw new InvalidDataException("Incomplete video segment.");
                    foreach (var frame in items)
                    {
                        token.ThrowIfCancellationRequested();
                        var picture = await DecodeAsync(frame, pixels, token);
                        sequence.Append(picture, tracker.Process(pixels, width, height));
                        progress.Report(sequence.Count * 100 / frames);
                    }
                }
                finally
                {
                    foreach (var item in items)
                        item.Dispose();
                }
            }
            return sequence;
        }
        finally
        {
            Array.Clear(pixels);
        }
    }

    private async Task<Photo> DecodeAsync(IRandomAccessStream input, byte[] pixels, CancellationToken token)
    {
        var decoder = await Decoder.CreateAsync(input).AsTask(token);
        if (decoder.PixelWidth != width || decoder.PixelHeight != height)
            throw new InvalidDataException("Unexpected thumbnail dimensions.");
        using var picture = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore)
            .AsTask(token);
        picture.CopyToBuffer(pixels.AsBuffer());
        var frame = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
        frame.Freeze();
        return new Photo(frame, default, Gesture.None);
    }
}
