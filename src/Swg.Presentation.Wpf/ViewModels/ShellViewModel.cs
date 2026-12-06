using System.Collections.ObjectModel;
using System.Windows.Input;
using Swg.Application.Abstractions;
using Swg.Application.Backup;
using Swg.Application.Workshop;
using Swg.Application.Library;
using Swg.Application.Mods;
using Swg.Application.Protection;
using Swg.Application.Scanning;
using Swg.Application.Restore;
using Swg.Presentation.Wpf.Infrastructure;
using Swg.Presentation.Wpf.Services;

namespace Swg.Presentation.Wpf.ViewModels;

public sealed class ShellViewModel : ObservableObject
{
    private readonly ILibraryQuery _query;

    private readonly IClock _clock;

    private readonly LibraryScanService _scan;

    private readonly IScanSessionStore _sessions;

    private readonly RestoreService _restore;

    private readonly IRuntimeInfoProvider _runtime;
    private readonly WorkshopCatalogSync _catalog;
    private readonly IndependentBackupService _backup;
    private readonly IDatabaseBackupService _dbBackup;
    private readonly IShellLauncher _shell;
    private readonly IAppLogger _logger;
    private readonly IProtectionTimingStore? _protectionTiming;
    private readonly IProtectionPolicy? _protectionPolicy;
    private readonly FullScanService? _fullScan;
    private readonly IModRepository? _mods;
    private readonly ModThumbnailService? _thumbnails;
    private readonly ProtectionService? _protection;
    private readonly ModCleanupService? _cleanup;
    private readonly IUserPrompt? _prompt;
    private readonly IUserSettings? _settings;

    private NavItemViewModel _selectedItem;
    private object _currentPage;
    private bool _isNavCollapsed;
    private bool _isLoading;
    private bool _started;
    private string _loadingText = "正在读取资料库…";

    public ShellViewModel(
        ThemeService theme,
        ILibraryQuery query,
        IClock clock,
        LibraryScanService scan,
        IScanSessionStore sessions,
        RestoreService restore,
        IRuntimeInfoProvider runtime,
        WorkshopCatalogSync catalog,
        IAppLogger logger,
        IndependentBackupService backup,
        IDatabaseBackupService dbBackup,
        IShellLauncher shell,
        IProtectionTimingStore? protectionTiming = null,
        IProtectionPolicy? protectionPolicy = null,
        FullScanService? fullScan = null,
        IModRepository? mods = null,
        ModThumbnailService? thumbnails = null,
        ProtectionService? protection = null,
        IUserSettings? settings = null,
        ModCleanupService? cleanup = null,
        IUserPrompt? prompt = null)
    {
        Theme = theme;
        _query = query;
        _clock = clock;
        _scan = scan;
        _sessions = sessions;
        _restore = restore;
        _runtime = runtime;
        _catalog = catalog;
        _logger = logger;
        _backup = backup;
        _dbBackup = dbBackup;
        _shell = shell;
        _protectionTiming = protectionTiming;
        _protectionPolicy = protectionPolicy;
        _fullScan = fullScan;
        _mods = mods;
        _thumbnails = thumbnails;
        _protection = protection;
        _cleanup = cleanup;
        _prompt = prompt;
        _settings = settings;

        NavItems = new ObservableCollection<NavItemViewModel>
        {
            new("overview", "总览", "\uE80F"),
            new("games", "游戏", "\uE7FC"),
            new("mods", "模组管理", "\uE8B7"),
            new("scan", "扫描中心", "\uE721"),
            new("protection", "保护中心", "\uE72E"),
            new("restore", "恢复中心", "\uE81C"),
            new("stats", "统计分析", "\uE9D2"),
            new("settings", "设置", "\uE713"),
            new("logs", "操作日志", "\uE7C3"),
            new("about", "关于", "\uE946"),
        };

        _selectedItem = NavItems[0];
        _currentPage = CreatePage(_selectedItem);

        SelectCommand = new RelayCommand(p =>
        {
            if (p is NavItemViewModel item)
            {
                Select(item);
            }
        });
    }

    public ObservableCollection<NavItemViewModel> NavItems { get; }

    public ThemeService Theme { get; }

    public ICommand SelectCommand { get; }

    public ICommand ToggleThemeCommand => new RelayCommand(() => Theme.IsDark = !Theme.IsDark);

    public NavItemViewModel SelectedItem
    {
        get => _selectedItem;
        private set => SetProperty(ref _selectedItem, value);
    }

    public object CurrentPage
    {
        get => _currentPage;
        private set => SetProperty(ref _currentPage, value);
    }

    /// <summary>窗口宽度 &lt; 1280 时折叠为 56（《04 UI 设计规范》§11.2）。P2 接入实际宽度判断。</summary>
    public bool IsNavCollapsed
    {
        get => _isNavCollapsed;
        set => SetProperty(ref _isNavCollapsed, value);
    }

    /// <summary>首屏/切页读取数据期间为 true，界面盖一层加载态，按钮不被“没反应”误会。</summary>
    public bool IsLoading
    {
        get => _isLoading;
        private set => SetProperty(ref _isLoading, value);
    }

    public string LoadingText
    {
        get => _loadingText;
        private set => SetProperty(ref _loadingText, value);
    }

    public string VersionLabel => "0.2.0 · 开发预览";

    public string LibraryStatusLabel => "资料库：未检查";

    public void Select(NavItemViewModel item)
    {
        SelectedItem = item;
        CurrentPage = CreatePage(item);
        _ = LoadCurrentAsync();
    }

    /// <summary>游戏页点进来：切到模组管理并按 AppID 过滤。页面是新建的，所以过滤状态要重新塞进去。</summary>
    private void OpenGame(long appId, string name)
    {
        SelectByKey("mods");
        if (CurrentPage is ModsViewModel mods)
        {
            mods.SetGame(appId, name);
            _ = mods.EnsureLoadedAsync();
        }
    }

    public void SelectByKey(string key)
    {
        if (key.StartsWith("mods:", StringComparison.Ordinal))
        {
            var rest = key["mods:".Length..];
            var split = rest.Split('|', 2);
            if (long.TryParse(split[0], out var appId))
            {
                OpenGame(appId, split.Length > 1 ? Uri.UnescapeDataString(split[1]) : $"AppID {appId}");
                return;
            }
        }

        var item = NavItems.FirstOrDefault(candidate => candidate.Key == key);
        if (item is not null)
        {
            Select(item);
        }
    }

    /// <summary>窗口显示后再拉首屏数据：只跑一次，加载期间界面照常响应。</summary>
    public async Task StartAsync()
    {
        if (_started)
        {
            return;
        }

        _started = true;
        await LoadCurrentAsync().ConfigureAwait(true);
    }

    /// <summary>
    /// 当前页需要的数据。加载失败不改状态、不假装成功。
    /// 快页面不闪加载层：超过 150ms 才把遮罩放出来，慢查询期间界面照常响应。
    /// </summary>
    public async Task LoadCurrentAsync(CancellationToken cancellationToken = default)
    {
        var load = LoadPageAsync(cancellationToken);
        if (await Task.WhenAny(load, Task.Delay(150)).ConfigureAwait(true) != load && !load.IsCompleted)
        {
            LoadingText = "正在读取资料库…";
            IsLoading = true;
        }

        try
        {
            await load.ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task LoadPageAsync(CancellationToken cancellationToken)
    {
        switch (CurrentPage)
        {
            case OverviewViewModel overview:
                await overview.EnsureLoadedAsync(cancellationToken).ConfigureAwait(true);
                break;
            case ModsViewModel mods:
                await mods.EnsureLoadedAsync(cancellationToken).ConfigureAwait(true);
                break;
            case IPageLoadable loadable:
                await loadable.LoadAsync(cancellationToken).ConfigureAwait(true);
                break;
        }
    }

    private object CreatePage(NavItemViewModel item) => item.Key switch
    {
        "overview" => new OverviewViewModel(_query, _clock, _scan, _sessions, key => SelectByKey(key)),
        "games" => new GamesViewModel(_query, OpenGame, _protectionPolicy),
        "mods" => new ModsViewModel(_query, _catalog, _logger, _protectionPolicy, _mods, _thumbnails, _protection, _cleanup, _prompt, _shell),
        "scan" => new ScansViewModel(_query, _scan, _sessions, _clock, _protectionTiming, _fullScan),
        "protection" => new ProtectionViewModel(_query, _backup),
        "restore" => new RestoreViewModel(_query, _restore),
        "stats" => new StatsViewModel(_query),
        "settings" => new SettingsViewModel(_runtime, Theme, _dbBackup, _shell, _settings),
        "logs" => new LogsViewModel(_query),
        "about" => new AboutViewModel(_runtime, _shell),
        _ => new PagePlaceholderViewModel(item.Title, "未定义页面。", "—"),
    };
}
