using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Swg.Desktop.ViewModels;

namespace Swg.Desktop.Diagnostics;

/// <summary>
/// 离线截图：把主窗口渲染成 PNG，用于出「深浅主题截图」和回归比对。
/// 只做渲染，不注入任何业务逻辑。
/// </summary>
public static class CaptureRunner
{
    public static void Run(string outputDirectory, int width = 1440, int height = 900, double scale = 2.0)
    {
        Directory.CreateDirectory(outputDirectory);

        var shell = new ShellViewModel();
        var window = new Views.MainWindow(shell)
        {
            Width = width,
            Height = height,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -4000,
            Top = -4000,
            ShowInTaskbar = false,
            ShowActivated = false
        };

        window.Show();
        Pump();

        var root = window.Content as FrameworkElement;
        if (root is null)
        {
            window.Close();
            return;
        }

        foreach (var dark in new[] { true, false })
        {
            shell.Theme.IsDark = dark;
            Pump();

            foreach (var nav in shell.NavItems)
            {
                shell.SelectCommand.Execute(nav);
                Pump();
                // 页面淡入是 120ms，截图前必须等它结束，否则会拍到半透明帧
                Thread.Sleep(200);
                Pump();
                Pump();

                var name = $"{nav.Key}-{(dark ? "dark" : "light")}.png";
                Render(root, Path.Combine(outputDirectory, name), scale);
            }
        }

        window.Close();
    }

    private static void Render(FrameworkElement element, string path, double scale)
    {
        element.UpdateLayout();

        var w = Math.Max(1, (int)Math.Round(element.ActualWidth));
        var h = Math.Max(1, (int)Math.Round(element.ActualHeight));

        var bitmap = new RenderTargetBitmap(
            (int)Math.Round(w * scale), (int)Math.Round(h * scale),
            96 * scale, 96 * scale, PixelFormats.Pbgra32);

        bitmap.Render(element);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(
            DispatcherPriority.ContextIdle,
            new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }
}
