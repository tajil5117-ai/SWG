using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Swg.Desktop.Diagnostics;
using Swg.Desktop.ViewModels;

namespace Swg.Desktop;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var benchIndex = Array.IndexOf(e.Args, "--bench");
        if (benchIndex >= 0)
        {
            var benchPath = e.Args.Length > benchIndex + 1 ? e.Args[benchIndex + 1] : null;
            BenchRunner.Run(benchPath);
            Shutdown();
            return;
        }

        var captureIndex = Array.IndexOf(e.Args, "--capture");
        if (captureIndex >= 0)
        {
            var directory = e.Args.Length > captureIndex + 1 ? e.Args[captureIndex + 1] : "screenshots";
            var scale = 2.0;
            var scaleIndex = Array.IndexOf(e.Args, "--scale");
            if (scaleIndex >= 0 && e.Args.Length > scaleIndex + 1 &&
                double.TryParse(e.Args[scaleIndex + 1], out var parsed))
            {
                scale = parsed;
            }

            CaptureRunner.Run(directory, 1440, 900, scale);
            Shutdown();
            return;
        }

        var shell = new ShellViewModel();
        MainWindow = new Views.MainWindow(shell);
        MainWindow.Show();
    }
}
