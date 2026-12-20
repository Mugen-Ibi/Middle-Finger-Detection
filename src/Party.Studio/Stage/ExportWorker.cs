using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Party.Studio.Stage;

internal static class ExportWorker
{
    // The encoder can request frames from a native thread. All WPF rendering
    // stays on one private STA with a dispatcher, even while the studio is busy.
    public static Task RunAsync(Func<Task> action, CancellationToken token)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            dispatcher.BeginInvoke(async () =>
            {
                try
                {
                    token.ThrowIfCancellationRequested();
                    await action();
                    done.SetResult();
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    done.SetCanceled(token);
                }
                catch (Exception ex)
                {
                    done.SetException(ex);
                }
                finally
                {
                    dispatcher.InvokeShutdown();
                }
            });
            Dispatcher.Run();
        })
        { IsBackground = true, Name = "Reaction export" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    public static void Render(RenderTargetBitmap target, StageScene scene, DisplayMode mode)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
            StageSurface.Draw(dc, scene, mode);
        target.Clear();
        target.Render(visual);
    }
}
