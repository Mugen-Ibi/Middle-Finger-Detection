using System.IO;
using System.Windows;
using Party.Core;
using Party.Vision;

namespace Party.Studio;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        Environment.SetEnvironmentVariable("ORT_DISABLE_TELEMETRY", "1");
        base.OnStartup(e);
        if (e.Args is ["--self-test"])
        {
            // Do not enumerate cameras or touch user settings for a package integrity check.
            int result;
            try
            {
                using var tracker = new HandTracker();
                result = tracker.CheckModels() ? 0 : 1;
            }
            catch (Exception)
            {
                result = 2;
            }
            Shutdown(result);
            return;
        }

        string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MiddleFingerDetection", "studio.json");
        var studio = new MainWindow(new ProfileStore(file));
        MainWindow = studio;
        if (e.Args is [var path] && Path.GetExtension(path).ToUpperInvariant() is ".JPG" or ".JPEG" or ".PNG" or ".MP4")
            studio.Loaded += async (_, _) => await studio.LoadMediaAsync(path);
        studio.Show();
    }
}
