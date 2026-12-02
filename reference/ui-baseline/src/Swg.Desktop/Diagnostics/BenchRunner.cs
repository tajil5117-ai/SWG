using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Swg.Desktop.Models;
using Swg.Desktop.Services;
using Swg.Desktop.ViewModels;

namespace Swg.Desktop.Diagnostics;

/// <summary>
/// 离线性能采样：数据构建、首帧、筛选、5000 行虚拟化滚动帧率、常驻内存。
/// 只读采样，不写业务状态；结果同时打印到 stdout 并落盘为 Markdown。
/// </summary>
public static class BenchRunner
{
    public static void Run(string? reportPath = null)
    {
        var sb = new StringBuilder();
        void Line(string s)
        {
            Console.WriteLine(s);
            sb.AppendLine(s);
        }

        // ---------- 1. 模拟数据构建 ----------
        var sw = Stopwatch.StartNew();
        var mods = MockData.BuildMods(5000);
        sw.Stop();
        Line($"data.build.5000.ms={sw.Elapsed.TotalMilliseconds:F1}");
        Line($"data.count={mods.Count}");

        // ---------- 2. 视图模型与视图装配 ----------
        sw.Restart();
        var modsVm = new ModsViewModel();
        sw.Stop();
        Line($"vm.mods.ctor.ms={sw.Elapsed.TotalMilliseconds:F1}");

        var shell = new ShellViewModel();
        var window = new Views.MainWindow(shell)
        {
            Width = 1440,
            Height = 900,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -4000,
            Top = -4000,
            ShowInTaskbar = false,
            ShowActivated = false
        };

        sw.Restart();
        window.Show();
        Pump();
        Pump();
        sw.Stop();
        Line($"window.firstframe.ms={sw.Elapsed.TotalMilliseconds:F1}");

        var modsNav = shell.NavItems.First(n => n.Key == "mods");
        sw.Restart();
        shell.SelectCommand.Execute(modsNav);
        Pump();
        Pump();
        sw.Stop();
        Line($"page.mods.firstframe.ms={sw.Elapsed.TotalMilliseconds:F1}");

        var grid = FindDescendant<DataGrid>(window);
        if (grid is null)
        {
            Line("grid.found=false");
            return;
        }

        var view = modsVm.View;
        Line($"grid.items.count={view.Cast<object>().Count()}");
        Line($"grid.rows.realized={CountRealized(grid)}");
        Line($"grid.virtualizing={VirtualizingPanel.GetIsVirtualizing(grid)} mode={VirtualizingPanel.GetVirtualizationMode(grid)}");

        // ---------- 3. 筛选 ----------
        var filterTimes = new List<double>();
        foreach (string? state in new string?[] { "missing", "conflict", "modified", "protected", null })
        {
            sw.Restart();
            modsVm.SelectedState = state!;
            view.Refresh();
            _ = view.Cast<object>().Count();
            Pump();
            sw.Stop();
            filterTimes.Add(sw.Elapsed.TotalMilliseconds);
        }

        Line($"filter.refresh.avg.ms={filterTimes.Average():F1}");
        Line($"filter.refresh.max.ms={filterTimes.Max():F1}");

        // ---------- 4. 搜索 ----------
        modsVm.SelectedState = string.Empty;
        var searchTimes = new List<double>();
        foreach (var q in new[] { "cargo", "夜色", "Nomad", "Fix", "" })
        {
            sw.Restart();
            modsVm.SearchText = q;
            view.Refresh();
            _ = view.Cast<object>().Count();
            Pump();
            sw.Stop();
            searchTimes.Add(sw.Elapsed.TotalMilliseconds);
        }

        Line($"search.refresh.avg.ms={searchTimes.Average():F1}");

        // ---------- 5. 5000 行滚动帧率 ----------
        var scroller = FindDescendant<ScrollViewer>(grid);
        if (scroller is not null)
        {
            var frames = 0;
            var render = new EventHandler((_, _) => frames++);
            CompositionTarget.Rendering += render;

            var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
            var elapsed = Stopwatch.StartNew();
            timer.Tick += (_, _) =>
            {
                var target = scroller.VerticalOffset + 90;
                if (target >= scroller.ScrollableHeight)
                {
                    scroller.ScrollToTop();
                }
                else
                {
                    scroller.ScrollToVerticalOffset(target);
                }

                if (elapsed.ElapsedMilliseconds > 2500)
                {
                    timer.Stop();
                }
            };
            timer.Start();

            var deadline = Stopwatch.StartNew();
            while (deadline.ElapsedMilliseconds < 2600)
            {
                Pump();
                Thread.Sleep(8);
            }

            timer.Stop();
            CompositionTarget.Rendering -= render;
            var fps = frames / (deadline.ElapsedMilliseconds / 1000.0);
            Line($"scroll.2500ms.frames={frames}");
            Line($"scroll.fps={fps:F1}");
            Line($"scroll.rows.realized={CountRealized(grid)}");
        }

        // ---------- 6. 主题切换 ----------
        sw.Restart();
        for (var i = 0; i < 10; i++)
        {
            shell.Theme.IsDark = i % 2 == 0;
            Pump();
        }

        sw.Stop();
        Line($"theme.toggle.avg.ms={sw.Elapsed.TotalMilliseconds / 10:F1}");

        // ---------- 7. 内存 ----------
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        using (var p = Process.GetCurrentProcess())
        {
            p.Refresh();
            Line($"mem.workingset.mb={p.WorkingSet64 / 1024.0 / 1024.0:F1}");
            Line($"mem.private.mb={p.PrivateMemorySize64 / 1024.0 / 1024.0:F1}");
        }

        Line($"mem.managed.mb={GC.GetTotalMemory(false) / 1024.0 / 1024.0:F1}");

        window.Close();

        if (!string.IsNullOrWhiteSpace(reportPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(reportPath))!);
            File.WriteAllText(reportPath, sb.ToString(), Encoding.UTF8);
        }
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    private static int CountRealized(DataGrid grid)
    {
        // ItemContainerGenerator 在虚拟化下只为已生成容器计数
        return Enumerable.Range(0, grid.Items.Count)
            .Count(i => grid.ItemContainerGenerator.ContainerFromIndex(i) is not null);
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        var queue = new Queue<DependencyObject>();
        queue.Enqueue(root);
        while (queue.Count > 0)
        {
            var node = queue.Dequeue();
            var children = VisualTreeHelper.GetChildrenCount(node);
            for (var i = 0; i < children; i++)
            {
                var child = VisualTreeHelper.GetChild(node, i);
                if (child is T match)
                {
                    return match;
                }

                queue.Enqueue(child);
            }
        }

        return null;
    }
}
