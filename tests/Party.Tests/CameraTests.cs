using Party.Studio.Capture;

namespace Party.Tests;

[TestClass]
public sealed class CameraTests
{
    public required TestContext TestContext { get; set; }

    [STATestMethod]
    [TestCategory("Hardware")]
    public async Task CameraCanStartPauseResumeAndReopen()
    {
        var requested = Environment.GetEnvironmentVariable("MFD_CAMERA_TEST_DEVICE");
        if (string.IsNullOrWhiteSpace(requested))
        {
            Assert.Inconclusive("Specify an exact color device name in MFD_CAMERA_TEST_DEVICE to opt in.");
            return;
        }
        var devices = await CameraCatalog.FindAsync(TestContext.CancellationToken);
        var target = Array.Find(devices, d => d.Name == requested);
        Assert.IsNotNull(target, $"Color devices: {string.Join(", ", devices.Select(d => d.Name))}");
        for (int run = 1; run <= 2; run++)
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
            stop.CancelAfter(TimeSpan.FromSeconds(25));
            var session = new CameraSession();
            int frames = 0;
            long first = 0, last = 0;
            List<double> times = [];
            try
            {
                await session.RunAsync(target, frame =>
                {
                    Assert.IsGreaterThan(last, frame.CapturedAt);
                    frames++;
                    if (frames == 1)
                    {
                        first = frame.CapturedAt;
                        TestContext.WriteLine($"Run {run}: {frame.Width}×{frame.Height}");
                    }
                    last = frame.CapturedAt;
                    Assert.AreEqual(frame.Width * frame.Height * 4, frame.Pixels.Length);
                    Assert.AreEqual(frames is > 30 and <= 40, frame.Options.Paused);
                    if (!frame.Options.Paused)
                        times.Add(frame.InferenceMs);
                    else
                    {
                        Assert.AreEqual(0, frame.Hands.Count);
                        Assert.AreEqual(0, frame.InferenceMs);
                    }
                    switch (frames)
                    {
                        case 30: session.Options = new(true, false); break;
                        case 40: session.Options = new(false, true); break;
                        case 60: stop.Cancel(); break;
                    }
                    return Task.CompletedTask;
                }, stop.Token);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                // Intentional stop, checked below.
            }
            Assert.AreEqual(60, frames);
            times.Sort();
            TestContext.WriteLine($"{frames} frames in {last - first} ms, median inference {times[times.Count / 2]:F1} ms, p95 {times[(int)(times.Count * 0.95)]:F1} ms");
        }
    }
}
