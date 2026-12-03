using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Swg.Application.Abstractions;
using Swg.Presentation.Wpf.Services;
using Swg.Presentation.Wpf.ViewModels;

using System.Windows.Controls;
using Swg.Presentation.Wpf.Views;

namespace Swg.App.Diagnostics;

/// <summary>
/// 骨架自检：建窗口、渲染深/浅两套主题、截图并输出 JSON。
/// 任何一项不满足即返回非 0——不允许"看起来起来了"就算通过。
/// </summary>
public static class SelfCheckRunner
{
    public static int Run(string outputDirectory, ShellViewModel viewModel, ThemeService theme, IAppLogger logger, int schemaVersion = 0)
    {
        try
        {
            Directory.CreateDirectory(outputDirectory);
            var window = new ShellWindow(viewModel)
            {
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = 0,
                Top = 0,
            };

            window.Show();
            Pump();

            var failures = new List<string>();
            if (viewModel.NavItems.Count != 9)
            {
                failures.Add($"导航项应为 9（含「游戏」页），实际 {viewModel.NavItems.Count}");
            }

            if (Math.Abs(window.MinWidth - 1120) > 0.1 || Math.Abs(window.MinHeight - 680) > 0.1)
            {
                failures.Add($"最小窗口应为 1120×680，实际 {window.MinWidth}×{window.MinHeight}");
            }

            // 尺寸合规：标题栏 44、导航 228、导航项 38（《04 UI 设计规范》§11）
            var titleBar = FindByName<FrameworkElement>(window, "TitleBar");
            var navPanel = FindByName<FrameworkElement>(window, "NavPanel");
            var navItem = FindDescendant<Button>(window, button => button.DataContext is NavItemViewModel);

            if (titleBar is null || Math.Abs(titleBar.ActualHeight - 44) > 0.5)
            {
                failures.Add($"标题栏高度应为 44，实际 {titleBar?.ActualHeight}");
            }

            if (navPanel is null || Math.Abs(navPanel.ActualWidth - 228) > 0.5)
            {
                failures.Add($"导航宽度应为 228，实际 {navPanel?.ActualWidth}");
            }

            if (navItem is null || Math.Abs(navItem.ActualHeight - 38) > 0.5)
            {
                failures.Add($"导航项高度应为 38，实际 {navItem?.ActualHeight}");
            }

            // 主题切换耗时：连续三次取中位数，红线 150ms（《04 UI 设计规范》§7 动画预算）
            var samples = new List<double>();
            for (var i = 0; i < 3; i++)
            {
                var watch = Stopwatch.StartNew();
                theme.IsDark = !theme.IsDark;
                window.UpdateLayout();
                watch.Stop();
                samples.Add(watch.Elapsed.TotalMilliseconds);
            }

            samples.Sort();
            var themeSwitchMs = Math.Round(samples[1], 1);
            if (themeSwitchMs > 150)
            {
                failures.Add($"主题切换耗时 {themeSwitchMs}ms 超过 150ms 红线");
            }

            if (!theme.IsDark)
            {
                theme.IsDark = true;
                Pump();
            }

            // 先把两个真实页面的数据装上再截图：空页面截图不能证明"接上了数据"。
            viewModel.SelectByKey("overview");
            viewModel.LoadCurrentAsync(CancellationToken.None).GetAwaiter().GetResult();
            Pump();
            Capture(window, Path.Combine(outputDirectory, "page-overview.png"));

            viewModel.SelectByKey("games");
            viewModel.LoadCurrentAsync(CancellationToken.None).GetAwaiter().GetResult();
            Pump();
            if (viewModel.CurrentPage is GamesViewModel games && games.Games.Count == 0)
            {
                failures.Add("游戏页：一个已安装游戏都没读到（应先跑一次 --library-scan）。");
            }

            Capture(window, Path.Combine(outputDirectory, "page-games.png"));

            viewModel.SelectByKey("mods");
            viewModel.LoadCurrentAsync(CancellationToken.None).GetAwaiter().GetResult();
            Pump();
            Capture(window, Path.Combine(outputDirectory, "page-mods.png"));

            // 点开第一行，验证展开区真的把副本/保护/操作记录查出来了。
            if (viewModel.CurrentPage is ModsViewModel modsPage && modsPage.SelectFirstAsync().GetAwaiter().GetResult() is { } selectedRow)
            {
                System.Threading.Thread.Sleep(300);
                Pump();
                Capture(window, Path.Combine(outputDirectory, "page-mods-detail.png"));
                if (!selectedRow.IsDetailLoaded)
                {
                    failures.Add("模组展开：选中一行后明细没有加载出来。");
                }
            }
            else
            {
                failures.Add("模组展开：列表里没有可选的行，展开无法验证。");
            }

            // 点游戏 → 进模组管理并只显示该 AppID：这是这个页面唯一真正的交互，必须点一次。
            viewModel.SelectByKey("games");
            viewModel.LoadCurrentAsync(CancellationToken.None).GetAwaiter().GetResult();
            Pump();
            if (viewModel.CurrentPage is GamesViewModel gamesPage)
            {
                var firstGame = gamesPage.Games.FirstOrDefault(g => g.HasMods);
                if (firstGame is null)
                {
                    failures.Add("游戏页：没有任何游戏带工坊模组，点进去的过滤没法验证。");
                }
                else
                {
                    gamesPage.OpenCommand.Execute(firstGame);
                    viewModel.LoadCurrentAsync(CancellationToken.None).GetAwaiter().GetResult();
                    Pump();
                    if (viewModel.CurrentPage is not ModsViewModel filtered || !filtered.HasGameFilter)
                    {
                        failures.Add($"游戏页：点了「{firstGame.Name}」没有进到按游戏过滤的模组页。");
                    }
                    else if (filtered.Rows.Count == 0)
                    {
                        failures.Add($"游戏页：进到「{firstGame.Name}」后一个模组都没显示。");
                    }

                    Capture(window, Path.Combine(outputDirectory, "page-mods-filtered.png"));
                }
            }

            // 扫描中心要证明"点了按钮真会跑一次扫描"，而不是截一张空表。
            viewModel.SelectByKey("scan");
            viewModel.LoadCurrentAsync(CancellationToken.None).GetAwaiter().GetResult();
            Pump();
            if (viewModel.CurrentPage is ScansViewModel scans)
            {
                scans.AutoProtect = false; // 自检只读：不许在真 Steam 目录上建链
                scans.StartQuickCommand.Execute(null);
                var deadline = DateTime.UtcNow.AddSeconds(60);
                while (scans.IsBusy && DateTime.UtcNow < deadline)
                {
                    Pump();
                    Thread.Sleep(50);
                }

                viewModel.LoadCurrentAsync(CancellationToken.None).GetAwaiter().GetResult();
                Pump();
                if (scans.Sessions.Count == 0)
                {
                    failures.Add("扫描中心：点了快速扫描但没有生成扫描记录。");
                }
            }

            if (viewModel.CurrentPage is ScansViewModel shotScans)
            {
                shotScans.AutoProtect = true; // 截图要显示真实的默认状态，而不是自检临时关掉的样子
                Pump();
            }

            Capture(window, Path.Combine(outputDirectory, "page-scan.png"));

            foreach (var page in new[] { "protection", "stats", "logs", "settings" })
            {
                viewModel.SelectByKey(page);
                viewModel.LoadCurrentAsync(CancellationToken.None).GetAwaiter().GetResult();
                Pump();
                Capture(window, Path.Combine(outputDirectory, $"page-{page}.png"));
            }

            // 恢复向导：走到"计划"这一步就停，不执行——自检不许动文件。
            viewModel.SelectByKey("restore");
            viewModel.LoadCurrentAsync(CancellationToken.None).GetAwaiter().GetResult();
            Pump();
            if (viewModel.CurrentPage is RestoreViewModel restorePage)
            {
                Capture(window, Path.Combine(outputDirectory, "page-restore.png"));
                if (restorePage.Backups.Count == 0)
                {
                    failures.Add("恢复向导：没有已校验的独立备份，第 1 步选对象无法验证。");
                }
                else
                {
                    restorePage.SelectModCommand.Execute(restorePage.Backups[0]);
                    WaitUntil(() => !restorePage.IsBusy && restorePage.Step >= 2, 10);
                    Pump();
                    if (restorePage.Step != 2)
                    {
                        failures.Add("恢复向导：选了模组但没有进入第 2 步选来源。");
                    }

                    Capture(window, Path.Combine(outputDirectory, "page-restore-sources.png"));
                    var source = restorePage.Sources.FirstOrDefault(row => row.Available);
                    if (source is null)
                    {
                        failures.Add("恢复向导：有备份却没有任何可用来源。");
                    }
                    else
                    {
                        restorePage.ChooseSourceCommand.Execute(source);
                        WaitUntil(() => !restorePage.IsBusy && restorePage.Step >= 3, 15);
                        Pump();
                        if (restorePage.Step != 3)
                        {
                            failures.Add("恢复向导：选了来源但没有生成恢复计划。");
                        }

                        Capture(window, Path.Combine(outputDirectory, "page-restore-plan.png"));

                        // 再点"返回"，确认能退回第 2 步而不是卡死。
                        restorePage.BackCommand.Execute(null);
                        Pump();
                        if (restorePage.Step != 2)
                        {
                            failures.Add("恢复向导：从计划页返回没有回到选来源。");
                        }
                    }
                }
            }

            viewModel.SelectByKey("overview");
            viewModel.LoadCurrentAsync(CancellationToken.None).GetAwaiter().GetResult();
            Pump();

            var darkPath = Path.Combine(outputDirectory, "shell-dark.png");
            Capture(window, darkPath);

            theme.IsDark = false;
            Pump();
            var lightPath = Path.Combine(outputDirectory, "shell-light.png");
            Capture(window, lightPath);

            var report = new
            {
                ok = failures.Count == 0,
                failures,
                navCount = viewModel.NavItems.Count,
                dbSchemaVersion = schemaVersion,
                minWidth = window.MinWidth,
                minHeight = window.MinHeight,
                width = window.ActualWidth,
                height = window.ActualHeight,
                themeAfterToggle = theme.IsDark,
                themeSwitchMs,
                titleBarHeight = titleBar?.ActualHeight,
                navWidth = navPanel?.ActualWidth,
                navItemHeight = navItem?.ActualHeight,
                darkScreenshot = Path.GetFullPath(darkPath),
                lightScreenshot = Path.GetFullPath(lightPath),
            };

            File.WriteAllText(Path.Combine(outputDirectory, "self-check.json"),
                JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));

            window.Close();
            logger.Info("app.selfcheck", "骨架自检完成", new Dictionary<string, object?>
            {
                ["ok"] = failures.Count == 0,
                ["nav"] = viewModel.NavItems.Count,
            });

            return failures.Count == 0 ? 0 : 2;
        }
        catch (Exception ex)
        {
            logger.Error("app.selfcheck.failed", "骨架自检失败", ex);
            return 3;
        }
    }

    private static void Capture(Window window, string path)
    {
        window.UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(window);
        var width = Math.Max(1, (int)Math.Round(window.ActualWidth * dpi.DpiScaleX));
        var height = Math.Max(1, (int)Math.Round(window.ActualHeight * dpi.DpiScaleY));

        var bitmap = new RenderTargetBitmap(width, height, 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
        bitmap.Render(window);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static T? FindByName<T>(FrameworkElement root, string name) where T : class
        => root.FindName(name) as T
           ?? (root as Window)?.FindName(name) as T;

    private static T? FindDescendant<T>(DependencyObject root, Func<T, bool> predicate) where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T typed && predicate(typed))
            {
                return typed;
            }

            if (FindDescendant(child, predicate) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>等某个条件成立，最多等 timeoutSeconds 秒；超时交给调用方报失败，这里不抛。</summary>
    private static void WaitUntil(Func<bool> condition, int timeoutSeconds)
    {
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            Pump();
            System.Threading.Thread.Sleep(50);
        }
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
            new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }
}
