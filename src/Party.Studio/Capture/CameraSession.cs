using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Channels;
using Party.Core;
using Party.Vision;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.MediaProperties;

namespace Party.Studio.Capture;

internal sealed record CaptureOptions(bool Paused, bool Economy);

// Pixels are borrowed. The consumer must finish copying them before its task completes.
internal readonly record struct CameraFrame(byte[] Pixels, int Width, int Height, long CapturedAt,
    HandFrame Hands, double InferenceMs, CaptureOptions Options);

internal interface ICameraSession
{
    CaptureOptions Options { get; set; }
    Task RunAsync(CameraDevice device, Func<CameraFrame, Task> present, CancellationToken cancellationToken);
}

internal sealed class CameraSession : ICameraSession
{
    private readonly record struct Pending(MediaFrameReference Frame, long Time);
    private readonly Channel<Pending> pending = Channel.CreateBounded<Pending>(
        new BoundedChannelOptions(1)
        {
            SingleReader = true,
            FullMode = BoundedChannelFullMode.DropOldest,
        }, static dropped => dropped.Frame.Dispose());

    private volatile CaptureOptions options = new(false, false);

    public static long Now => (long)Stopwatch.GetElapsedTime(0).TotalMilliseconds;

    public CaptureOptions Options
    {
        get => options;
        set => options = value;
    }

    /// <summary>Start on the STA thread for Windows camera consent. One run per instance.</summary>
    public async Task RunAsync(CameraDevice device, Func<CameraFrame, Task> present, CancellationToken cancellationToken)
    {
        using var opening = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        opening.CancelAfter(TimeSpan.FromSeconds(15));
        using var camera = new MediaCapture();
        await camera.InitializeAsync(new MediaCaptureInitializationSettings
        {
            SourceGroup = device.Group,
            SharingMode = MediaCaptureSharingMode.SharedReadOnly,
            StreamingCaptureMode = StreamingCaptureMode.Video,
            MemoryPreference = MediaCaptureMemoryPreference.Cpu,
        }).AsTask(opening.Token);

        var source = camera.FrameSources[device.SourceId];
        using var reader = await CreateReaderAsync(camera, source, opening.Token);
        reader.AcquisitionMode = MediaFrameReaderAcquisitionMode.Realtime;
        reader.FrameArrived += OnFrame;
        camera.Failed += OnFailure;
        bool started = false;
        try
        {
            var status = await reader.StartAsync().AsTask(opening.Token);
            if (status != MediaFrameReaderStartStatus.Success)
                throw new InvalidOperationException($"Camera unavailable ({status}).");
            started = true;
            opening.CancelAfter(Timeout.InfiniteTimeSpan);
            await Task.Run(() => ConsumeAsync(present, cancellationToken), cancellationToken);
        }
        finally
        {
            camera.Failed -= OnFailure;
            reader.FrameArrived -= OnFrame;
            pending.Writer.TryComplete();
            while (pending.Reader.TryRead(out var frame))
                frame.Frame.Dispose();
            if (started)
                await reader.StopAsync().AsTask(CancellationToken.None)
                    .WaitAsync(TimeSpan.FromSeconds(3), CancellationToken.None);
        }
    }

    private static async Task<MediaFrameReader> CreateReaderAsync(MediaCapture camera, MediaFrameSource source,
        CancellationToken cancellationToken)
    {
        var format = source.CurrentFormat?.VideoFormat;
        if (format is { Width: > 0, Height: > 0 } && Math.Max(format.Width, format.Height) > 1280)
        {
            double scale = 1280d / Math.Max(format.Width, format.Height);
            var size = new BitmapSize
            {
                Width = (uint)Math.Round(format.Width * scale / 2) * 2,
                Height = (uint)Math.Round(format.Height * scale / 2) * 2,
            };
            try
            {
                return await camera.CreateFrameReaderAsync(source, MediaEncodingSubtypes.Bgra8, size)
                    .AsTask(cancellationToken);
            }
            catch (Exception e) when (e is not OperationCanceledException and not UnauthorizedAccessException)
            {
                // Some camera drivers expose BGRA only at their native size.
            }
        }
        try
        {
            return await camera.CreateFrameReaderAsync(source, MediaEncodingSubtypes.Bgra8).AsTask(cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException and not UnauthorizedAccessException)
        {
            // Ask for the driver's native stream if it cannot negotiate a converted reader.
            cancellationToken.ThrowIfCancellationRequested();
            return await camera.CreateFrameReaderAsync(source).AsTask(cancellationToken);
        }
    }

    private void OnFailure(MediaCapture sender, MediaCaptureFailedEventArgs args) =>
        pending.Writer.TryComplete(new InvalidOperationException("Camera disconnected."));

    private void OnFrame(MediaFrameReader sender, MediaFrameArrivedEventArgs args)
    {
        try
        {
            var frame = sender.TryAcquireLatestFrame();
            if (frame is not null && !pending.Writer.TryWrite(new(frame, Now)))
                frame.Dispose();
        }
        catch (Exception error)
        {
            // Driver callbacks cannot propagate exceptions across the WinRT boundary.
            pending.Writer.TryComplete(error);
        }
    }

    private async Task ConsumeAsync(Func<CameraFrame, Task> present, CancellationToken cancellationToken)
    {
        using var tracker = new HandTracker();
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        byte[] pixels = [];
        long lastPresented = 0;
        long deadline = Now + 16000;
        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                stall.CancelAfter(TimeSpan.FromSeconds(lastPresented == 0 ? 15 : 5));
                var sample = await pending.Reader.ReadAsync(stall.Token);
                using var frame = sample.Frame;
                var settings = options;
                if (Now > deadline)
                    throw new TimeoutException("No current video frames.");
                if (sample.Time - lastPresented < (settings.Economy ? 62 : 29) || Now - sample.Time > 250)
                    continue;

                using var bitmap = frame.VideoMediaFrame?.SoftwareBitmap;
                if (bitmap is null)
                    continue;
                int width = bitmap.PixelWidth, height = bitmap.PixelHeight;
                if (width < 2 || height < 2 || (long)width * height > 4096 * 2160)
                    throw new NotSupportedException("Unsupported camera resolution.");
                int length = checked(width * height * 4);
                if (length != pixels.Length)
                {
                    Array.Clear(pixels);
                    pixels = GC.AllocateUninitializedArray<byte>(length);
                }
                using var converted = bitmap.BitmapPixelFormat == BitmapPixelFormat.Bgra8 ? null :
                    SoftwareBitmap.Convert(bitmap, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore);
                (converted ?? bitmap).CopyToBuffer(pixels.AsBuffer());
                if (settings.Paused || sample.Time - lastPresented > HoldGate.MaxFrameGapMs)
                    tracker.Reset();
                long begin = Stopwatch.GetTimestamp();
                var hands = settings.Paused ? default : tracker.Process(pixels, width, height);
                var elapsed = Stopwatch.GetElapsedTime(begin);
                if (Now - sample.Time > 350)
                    continue;

                await present(new(pixels, width, height, sample.Time, hands,
                    settings.Paused ? 0 : elapsed.TotalMilliseconds, settings));
                lastPresented = sample.Time;
                deadline = Now + 5000;
            }
        }
        catch (OperationCanceledException) when (stall.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("Camera stalled.");
        }
        finally
        {
            Array.Clear(pixels);
        }
    }
}
