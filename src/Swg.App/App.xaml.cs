using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Swg.App.Configuration;
using Swg.App.Diagnostics;
using Swg.App.Startup;
using Swg.Application.Abstractions;
using Swg.Application.Rules;
using Swg.Application.Library;
using Swg.Application.Mods;
using Swg.Application.Scanning;
using Swg.Application.Backup;
using Swg.Application.Probe;
using Swg.Application.Restore;
using Swg.Application.Workshop;
using Swg.Application.Protection;
using Swg.Infrastructure.Data;
using Swg.Infrastructure.Network;
using Swg.Infrastructure.Data.Migrations;
using Swg.Infrastructure.Data.Queries;
using Swg.Infrastructure.Data.Repositories;
using Swg.Infrastructure.FileSystem;
using Swg.Infrastructure.Steam;
using Swg.Infrastructure.Windows;
using Swg.Infrastructure.Data.Repositories;
using Swg.Infrastructure.Logging;
using Swg.Infrastructure.Time;
using Swg.Presentation.Wpf.Services;
using Swg.Presentation.Wpf.ViewModels;
using Swg.Presentation.Wpf.Views;

namespace Swg.App;

/// <summary>
/// 组合根：唯一允许同时引用四层的位置（《06 技术架构》§10）。
/// 启动顺序：单实例 → 配置 → 日志 → 全局异常 → 自检/安全模式 → 主窗口。
/// </summary>
public partial class App : global::System.Windows.Application
{
    private const string InstanceMutexName = @"Global\SWG.SingleInstance.{6B2F0C11-6C4E-4B3A-9E4D-1D2B7F0A9C31}";

    private Mutex? _instanceMutex;
    private ServiceProvider? _services;
    private IAppLogger? _logger;
    private bool _ownsMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var options = StartupOptions.Parse(e.Args);

        _instanceMutex = new Mutex(true, InstanceMutexName, out var isFirstInstance);
        _ownsMutex = isFirstInstance;
        if (!isFirstInstance)
        {
            Shutdown(0);
            return;
        }

        var settings = AppSettings.Load(AppContext.BaseDirectory);

        var collection = new ServiceCollection();
        collection.AddSingleton<IClock, SystemClock>();
        collection.AddSingleton<IAppLogger>(sp => new JsonLineFileLogger(
            settings.LogDirectory, sp.GetRequiredService<IClock>()));
        collection.AddSingleton(settings);
        var databaseOptions = DatabaseOptions.ForDataRoot(settings.DataRoot);
        collection.AddSingleton(databaseOptions);
        collection.AddSingleton(sp => new SwgDatabase(
            sp.GetRequiredService<DatabaseOptions>()));
        collection.AddSingleton<IModRepository, ModRepository>();
        collection.AddSingleton<IScanSessionStore, ScanSessionStore>();
        collection.AddSingleton<IRuntimeInfoProvider, RuntimeInfoProvider>();
        collection.AddSingleton<IDatabaseBackupService>(sp => new SqliteDatabaseBackupService(
            sp.GetRequiredService<SwgDatabase>(),
            sp.GetRequiredService<IClock>(),
            sp.GetRequiredService<IAppLogger>()));
        collection.AddSingleton<IDatabaseRestoreService>(sp => new SqliteDatabaseRestoreService(
            sp.GetRequiredService<SwgDatabase>(),
            sp.GetRequiredService<IDatabaseBackupService>(),
            sp.GetRequiredService<IClock>(),
            sp.GetRequiredService<IAppLogger>()));
        collection.AddSingleton<IShellLauncher, ShellLauncher>();
        collection.AddSingleton<ProtectionPolicyStore>();
        collection.AddSingleton<IProtectionPolicy>(sp => sp.GetRequiredService<ProtectionPolicyStore>());
        collection.AddSingleton<IProtectionTimingStore>(sp => sp.GetRequiredService<ProtectionPolicyStore>());
        collection.AddSingleton<ILibraryQuery, SqliteLibraryQuery>();
        collection.AddSingleton<IMissingIconSource>(sp => (IMissingIconSource)sp.GetRequiredService<ILibraryQuery>());
        collection.AddSingleton<IGameCoverResolver>(sp => new GameCoverResolver(sp.GetRequiredService<SteamWorkshopSource>()));
        collection.AddSingleton<IUserSettings, SettingStore>();
        collection.AddSingleton<IThumbnailDownloader>(sp => new HttpThumbnailDownloader(
            sp.GetRequiredService<IFileMoveGateway>()));
        collection.AddSingleton(sp => new ModThumbnailService(
            sp.GetRequiredService<IMissingIconSource>(),
            sp.GetRequiredService<IModRepository>(),
            sp.GetRequiredService<IUserSettings>(),
            sp.GetRequiredService<IThumbnailDownloader>(),
            sp.GetRequiredService<IAppLogger>(),
            System.IO.Path.Combine(settings.DataRoot, "icons")));
        collection.AddSingleton<IOperationLogRepository, OperationLogRepository>();
        collection.AddSingleton<SteamProbeRunner>();
        collection.AddSingleton<DiagnoseRunner>();
        collection.AddSingleton<IFileIdentityProbe, FileIdentityProbe>();
        collection.AddSingleton<IHardLinkGateway, HardLinkGateway>();
        collection.AddSingleton<IFileTree, FileTree>();
        collection.AddSingleton<IFileMoveGateway, FileMoveGateway>();
        collection.AddSingleton<IProtectionRepository, ProtectionRepository>();
        collection.AddSingleton<ProtectionService>();
        collection.AddSingleton<IModCleanupGateway, ModCleanupGateway>();
        collection.AddSingleton<IModCleanupRepository, ModCleanupRepository>();
        collection.AddSingleton<IUserPrompt, WpfUserPrompt>();
        collection.AddSingleton(sp => new ModCleanupService(
            sp.GetRequiredService<IModCleanupRepository>(),
            sp.GetRequiredService<IModCleanupGateway>(),
            sp.GetRequiredService<IFileTree>(),
            sp.GetRequiredService<IClock>(),
            sp.GetRequiredService<IAppLogger>(),
            System.IO.Path.Combine(settings.DataRoot, "Isolated")));
        collection.AddSingleton<RestoreProtectionService>();
        collection.AddSingleton<IFileHasher, FileHasher>();
        collection.AddSingleton<IFileCopyGateway, FileCopier>();
        collection.AddSingleton<IBaselineRepository, BaselineRepository>();
        collection.AddSingleton<IndependentBackupService>();
        collection.AddSingleton<FullScanService>();
        collection.AddSingleton<IWorkshopProbeGateway, HttpWorkshopProbeGateway>();
        collection.AddSingleton<IWorkshopProbeRepository, WorkshopProbeRepository>();
        collection.AddSingleton<PlatformCheckService>();
        collection.AddSingleton<WorkshopContentLocator>();
        collection.AddSingleton<IRestoreRepository, RestoreRepository>();
        collection.AddSingleton<RestoreService>();
        collection.AddSingleton<IDelistedBackupHook>(provider => new DelistedBackupHook(
            provider.GetRequiredService<IProtectionRepository>(),
            provider.GetRequiredService<IndependentBackupService>(),
            provider.GetRequiredService<WorkshopContentLocator>(),
            provider.GetRequiredService<IModRepository>(),
            provider.GetRequiredService<IAppLogger>(),
            settings.DataRoot));
        collection.AddSingleton<SteamWorkshopReader>();
        collection.AddSingleton<SteamWorkshopSource>();
        collection.AddSingleton<IWorkshopSource>(sp => sp.GetRequiredService<SteamWorkshopSource>());
        collection.AddSingleton<ILibraryRootRepository, LibraryRootRepository>();
        collection.AddSingleton<IGameRepository, GameRepository>();
        collection.AddSingleton<IModMetadataReader, WorkshopMetadataReader>();
        collection.AddSingleton<IWorkshopCatalogGateway>(new SteamWorkshopCatalogGateway());
        collection.AddSingleton<CatalogRunner>();
        collection.AddSingleton<IModCopyRepository, ModCopyRepository>();
        collection.AddSingleton<IWorkshopCatalogRepository, WorkshopCatalogRepository>();
        collection.AddSingleton(provider => new WorkshopCatalogSync(
            provider.GetRequiredService<IWorkshopCatalogGateway>(),
            provider.GetRequiredService<IWorkshopCatalogRepository>(),
            provider.GetRequiredService<IClock>(),
            provider.GetRequiredService<IAppLogger>(),
            TimeSpan.FromDays(7)));
        collection.AddSingleton<LibraryScanService>();
        collection.AddSingleton<ThemeService>();
        collection.AddSingleton<ShellViewModel>();
        collection.AddSingleton<ShellWindow>();
        _services = collection.BuildServiceProvider();

        _logger = _services.GetRequiredService<IAppLogger>();
        HookGlobalExceptions();

        _logger.Info("app.startup", "SWG 启动", new Dictionary<string, object?>
        {
            ["version"] = typeof(App).Assembly.GetName().Version?.ToString(),
            ["safeMode"] = options.SafeMode,
            ["dataRoot"] = settings.DataRoot,
        });

        if (options.SteamProbeAppId is { } probeAppId)
        {
            var code = _services.GetRequiredService<SteamProbeRunner>().Run(probeAppId, System.IO.Path.Combine(settings.DataRoot, "probe"));
            Shutdown(code);
            return;
        }

        if (options.Diagnose)
        {
            // 只读：不写档案，只把"看见了什么"倒进 probe/diagnose.json。
            // 但要把数据库打开：扫描记录（scan_session）是判断"磁盘上有、库里没有"的关键证据。
            // 放到线程池跑：InitializeAsync 里有 await，直接在 UI 线程同步等待会死锁，窗口就永远不出来。
            var code = Task.Run(() =>
            {
                try
                {
                    _services.GetRequiredService<SwgDatabase>()
                        .InitializeAsync(warn: message => Console.WriteLine("warn: " + message))
                        .GetAwaiter()
                        .GetResult();
                }
                catch (Exception ex)
                {
                    // 数据库打不开也要出报告：诊断的价值在于"看得见什么"，不该被一个坏库拦住。
                    Console.WriteLine("warn: 数据库打不开，跳过扫描记录（" + ex.GetType().Name + ": " + ex.Message + "）");
                }

                return _services.GetRequiredService<DiagnoseRunner>()
                    .Run(System.IO.Path.Combine(settings.DataRoot, "probe"));
            }).GetAwaiter().GetResult();
            Shutdown(code);
            return;
        }

        if (options.DbBackup)
        {
            var backupService = _services.GetRequiredService<IDatabaseBackupService>();
            var backupResult = backupService.Backup("cli");
            Console.WriteLine(backupResult.Success
                ? $"db backup ok {backupResult.Path} {backupResult.SizeBytes}"
                : $"db backup failed {backupResult.Error}");
            Shutdown(backupResult.Success ? 0 : 9);
            return;
        }

        if (options.DbRestorePath is { } restorePath)
        {
            var restoreDatabase = _services.GetRequiredService<SwgDatabase>();
            var restoreService = _services.GetRequiredService<IDatabaseRestoreService>();
            var result = restoreService.Restore(restorePath, "cli");
            if (result.Success)
            {
                // 备份可能来自较旧的 schema：恢复后跑一次迁移，把库补到当前版本。
                var outcome = restoreDatabase.InitializeAsync(warn: message => Console.WriteLine("warn: " + message))
                    .GetAwaiter()
                    .GetResult();
                Console.WriteLine(
                    $"db restore ok from={result.RestoredFrom} source={result.SourceSchemaVersion} tables={result.Tables} pre={result.PreRestoreBackup} schema={restoreDatabase.SchemaVersion} migrated={outcome.FromVersion}->{outcome.ToVersion}");
                Shutdown(0);
            }
            else
            {
                Console.WriteLine("db restore failed: " + result.Error);
                Shutdown(9);
            }

            return;
        }

        if (options.DbCheck)
        {
            try
            {
                var probe = _services.GetRequiredService<SwgDatabase>();
                var outcome = probe.InitializeAsync(warn: message => Console.WriteLine("warn: " + message))
                    .GetAwaiter()
                    .GetResult();
                Console.WriteLine($"db ok schema={probe.SchemaVersion} from={outcome.FromVersion} to={outcome.ToVersion}");
                Shutdown(0);
            }
            catch (Exception ex)
            {
                Console.WriteLine("db failed: " + ex);
                Shutdown(9);
            }

            return;
        }

        // 数据库必须先就绪再看界面：迁移失败时宁可不启动，也不能带着半套 schema 跑（§9 启动顺序）。
        var database = _services.GetRequiredService<SwgDatabase>();
        MigrationOutcome migration;
        try
        {
            migration = database.InitializeAsync(
                    warn: message => _logger.Warn("db.migration.backup", message))
                .GetAwaiter()
                .GetResult();
        }
        catch (Exception ex)
        {
            _logger.Error("db.migration", "数据库迁移失败，已回滚，程序不启动", ex);
            MessageBox.Show(
                "数据库升级失败，数据保持原状未被破坏，程序将退出。\n\n" + ex.Message,
                "SWG", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(4);
            return;
        }

        _logger.Info("db.ready", "数据库就绪", new Dictionary<string, object?>
        {
            ["schemaVersion"] = database.SchemaVersion,
            ["from"] = migration.FromVersion,
            ["to"] = migration.ToVersion,
            ["applied"] = string.Join(',', migration.Applied),
        });

        if (options.LibraryScan)
        {
            try
            {
                // 命令行扫描也要留扫描记录，否则总览的“最近扫描”永远是空的。
                var sessions = _services.GetRequiredService<IScanSessionStore>();
                var clock = _services.GetRequiredService<IClock>();
                var sessionId = sessions.StartAsync("quick", clock.UtcNow).GetAwaiter().GetResult();
                int scanCode;
                try
                {
                    var scan = LibraryScanRunner
                        .RunAsync(_services.GetRequiredService<LibraryScanService>(), settings.DataRoot)
                        .GetAwaiter()
                        .GetResult();
                    scanCode = scan.Code;
                    sessions.FinishAsync(
                            sessionId,
                            clock.UtcNow,
                            scanCode == 0 ? "succeeded" : "failed",
                            scan.Summary.ItemCount,
                            scan.Summary.Issues.Count,
                            null,
                            scan.Summary.Issues)
                        .GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    sessions.FinishAsync(sessionId, clock.UtcNow, "failed", 0, 0, ex.Message).GetAwaiter().GetResult();
                    throw;
                }

                AppendOperation("scan", "资料库扫描", null, scanCode);
                Shutdown(scanCode);
            }
            catch (Exception ex)
            {
                _logger.Error("library.scan", "资料库扫描失败", ex);
                Shutdown(5);
            }

            return;
        }

        if (options.FullScan)
        {
            try
            {
                var sessions = _services.GetRequiredService<IScanSessionStore>();
                var clock = _services.GetRequiredService<IClock>();
                var full = _services.GetRequiredService<FullScanService>();
                var sessionId = sessions.StartAsync("full", clock.UtcNow).GetAwaiter().GetResult();
                int code;
                FullScanSummary? summary = null;
                try
                {
                    summary = full.RunAsync(null, CancellationToken.None).GetAwaiter().GetResult();
                    code = summary.Issues.Count == 0 ? 0 : 3;
                    sessions.FinishAsync(
                            sessionId,
                            clock.UtcNow,
                            "succeeded",
                            summary.FilesScanned,
                            summary.Issues.Count,
                            null,
                            summary.Issues)
                        .GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    sessions.FinishAsync(sessionId, clock.UtcNow, "failed", 0, 0, ex.Message).GetAwaiter().GetResult();
                    throw;
                }

                var probeDirectory = System.IO.Path.Combine(settings.DataRoot, "probe");
                System.IO.Directory.CreateDirectory(probeDirectory);
                System.IO.File.WriteAllText(
                    System.IO.Path.Combine(probeDirectory, "full-scan.json"),
                    System.Text.Json.JsonSerializer.Serialize(
                        new
                        {
                            ok = summary.Issues.Count == 0,
                            summary.FilesScanned,
                            summary.FilesVerified,
                            summary.FilesModified,
                            summary.FilesMissing,
                            summary.FilesUnknown,
                            summary.BackupsChecked,
                            summary.BackupsFailed,
                            summary.LinksChecked,
                            summary.LinksBroken,
                            seconds = summary.Duration.TotalSeconds,
                            issues = summary.Issues.Take(200).ToList(),
                        },
                        new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));

                AppendOperation("scan", "完整扫描", null, code);
                _logger.Info("scan.full.cli", summary.OneLine, null);
                Shutdown(code);
            }
            catch (Exception ex)
            {
                _logger.Error("scan.full", "完整扫描失败", ex);
                Shutdown(7);
            }

            return;
        }

        if (options.ProtectCount > 0)
        {
            try
            {
                var protectCode = ProtectionRunner
                    .RunAsync(
                        _services.GetRequiredService<IModRepository>(),
                        _services.GetRequiredService<IModCopyRepository>(),
                        _services.GetRequiredService<ILibraryRootRepository>(),
                        _services.GetRequiredService<ProtectionService>(),
                        settings.DataRoot,
                        options.ProtectCount,
                        options.ProtectModId)
                    .GetAwaiter()
                    .GetResult();
                AppendOperation("protect", "建立硬链接保护", options.ProtectModId?.ToString(), protectCode);
                Shutdown(protectCode);
            }
            catch (Exception ex)
            {
                _logger.Error("protection.run", "建立硬链接保护失败", ex);
                Shutdown(6);
            }

            return;
        }

        if (options.BackupModId is { } backupMod)
        {
            try
            {
                var backupCode = BackupRunner
                    .RunAsync(
                        _services.GetRequiredService<IModRepository>(),
                        _services.GetRequiredService<IModCopyRepository>(),
                        _services.GetRequiredService<ILibraryRootRepository>(),
                        _services.GetRequiredService<IFileTree>(),
                        _services.GetRequiredService<IFileHasher>(),
                        _services.GetRequiredService<IBaselineRepository>(),
                        _services.GetRequiredService<IProtectionRepository>(),
                        _services.GetRequiredService<IndependentBackupService>(),
                        settings.DataRoot,
                        backupMod,
                        options.BackupVerify)
                    .GetAwaiter()
                    .GetResult();
                AppendOperation("backup", "建立独立备份", backupMod.ToString(), backupCode);
                Shutdown(backupCode);
            }
            catch (Exception ex)
            {
                _logger.Error("backup.run", "独立备份失败", ex);
                Shutdown(7);
            }

            return;
        }

        if (options.RestorePlanModId is { } planModId)
        {
            Shutdown(RestoreRunner.RunPlan(
                _services.GetRequiredService<RestoreService>(),
                _services.GetRequiredService<IModRepository>(),
                planModId,
                settings.DataRoot));
            return;
        }

        if (options.RestorePlanId is { } planId)
        {
            Shutdown(RestoreRunner.Run(
                planId,
                _services.GetRequiredService<RestoreService>(),
                settings.DataRoot));
            return;
        }

        if (options.CatalogSyncCount > 0)
        {
            var catalogCode = _services.GetRequiredService<CatalogRunner>()
                .Run(0, options.CatalogSyncCount, settings.DataRoot);
            AppendOperation("probe", "工坊信息同步", null, catalogCode);
            Shutdown(catalogCode);
            return;
        }

        if (options.PlatformCheckCount > 0)
        {
            var platformCode = PlatformCheckRunner
                .RunAsync(
                    _services.GetRequiredService<PlatformCheckService>(),
                    settings.DataRoot,
                    options.PlatformCheckCount)
                .GetAwaiter()
                .GetResult();
            AppendOperation("probe", "平台状态检查", null, platformCode);
            Shutdown(platformCode);
            return;
        }

        var theme = _services.GetRequiredService<ThemeService>();
        var shell = _services.GetRequiredService<ShellViewModel>();

        if (options.SafeMode)
        {
            _logger.Warn("app.startup.safeMode", "安全模式：跳过主题应用与自动任务");
        }
        else
        {
            theme.Apply(settings.DarkTheme);
        }

        if (options.SelfCheckDirectory is { } directory)
        {
            var code = SelfCheckRunner.Run(directory, shell, theme, _logger, database.SchemaVersion);
            Shutdown(code);
            return;
        }

        var window = _services.GetRequiredService<ShellWindow>();
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _logger?.Info("app.exit", "SWG 退出", new Dictionary<string, object?> { ["code"] = e.ApplicationExitCode });
        if (_services is not null)
        {
            _services.Dispose();
        }

        if (_ownsMutex)
        {
            _instanceMutex?.ReleaseMutex();
        }

        _instanceMutex?.Dispose();
        base.OnExit(e);
    }


    /// <summary>命令行诊断跑过的操作也写进操作日志：日志里不能只有界面发起的操作。</summary>
    private void AppendOperation(string category, string action, string? target, int code)
    {
        try
        {
            if (_services is not { } services)
            {
                return;
            }

            var logs = services.GetRequiredService<IOperationLogRepository>();
            var entry = new OperationLogEntry(
                DateTimeOffset.Now,
                category,
                action,
                target,
                code == 0 ? "ok" : "failed",
                OperationLevel.PreAuthorized,
                DetailJson: $"{{\"exitCode\":{code}}}");
            logs.AppendAsync(entry).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            _logger?.Warn("operation.log", "写操作日志失败", new Dictionary<string, object?> { ["error"] = ex.Message });
        }
    }

    private void HookGlobalExceptions()
    {
        DispatcherUnhandledException += (_, args) =>
        {
            _logger?.Error("app.unhandled.ui", "界面线程未处理异常", args.Exception);
            MessageBox.Show(
                "SWG 遇到未处理的错误，已记录日志。程序将关闭。\n\n" + args.Exception.Message,
                "SWG", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
            Shutdown(1);
        };

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            _logger?.Error("app.unhandled.domain", "非界面线程未处理异常", args.ExceptionObject as Exception);

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            _logger?.Error("app.unhandled.task", "未观察的任务异常", args.Exception);
            args.SetObserved();
        };
    }
}
