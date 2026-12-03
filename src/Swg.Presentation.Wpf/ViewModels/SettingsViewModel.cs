using System.Windows.Input;
using Swg.Application.Abstractions;
using Swg.Presentation.Wpf.Infrastructure;
using Swg.Presentation.Wpf.Services;

namespace Swg.Presentation.Wpf.ViewModels;

/// <summary>
/// 设置页只放“看得见的事实 + 真能点的动作”。改配置仍然要改 appsettings.json，
/// 这里不摆看起来能改、其实什么都没做的开关。
/// </summary>
public sealed class SettingsViewModel : ObservableObject, IPageLoadable
{
    private readonly IRuntimeInfoProvider _info;
    private readonly ThemeService _theme;
    private readonly IDatabaseBackupService? _backup;
    private readonly IShellLauncher? _shell;
    private readonly IUserSettings? _settings;
    private bool _downloadThumbnails;
    private RuntimeInfo? _current;
    private string _status = "改配置请直接编辑 appsettings.json，然后重启程序。";

    public SettingsViewModel(
        IRuntimeInfoProvider info,
        ThemeService theme,
        IDatabaseBackupService? backup = null,
        IShellLauncher? shell = null,
        IUserSettings? settings = null)
    {
        _info = info;
        _theme = theme;
        _backup = backup;
        _shell = shell;
        _settings = settings;
        ToggleThemeCommand = new RelayCommand(p => _theme.IsDark = p is not true);
        OpenDataCommand = new RelayCommand(_ => OpenFolder(DataRoot));
        OpenLogsCommand = new RelayCommand(_ => OpenFolder(LogDirectory));
        BackupDatabaseCommand = new RelayCommand(_ => _ = BackupDatabaseAsync(), _ => _backup is not null);
    }

    public ICommand ToggleThemeCommand { get; }

    public ICommand OpenDataCommand { get; }

    public ICommand OpenLogsCommand { get; }

    public ICommand BackupDatabaseCommand { get; }

    /// <summary>
    /// 从工坊补全缩略图的开关。开了才会在同步工坊信息、打开模组页时下载缺失图片；
    /// 关掉只是不再下载，已经存到本地 icons 目录的图片不会删。
    /// </summary>
    public bool DownloadThumbnails
    {
        get => _downloadThumbnails;
        set
        {
            if (!SetProperty(ref _downloadThumbnails, value))
            {
                return;
            }

            _ = SaveDownloadThumbnailsAsync(value);
        }
    }

    private async Task SaveDownloadThumbnailsAsync(bool value)
    {
        if (_settings is null)
        {
            return;
        }

        try
        {
            await _settings.SetBoolAsync(SettingKeys.DownloadThumbnails, value).ConfigureAwait(true);
            Status = value
                ? "已开启：下次同步工坊信息或打开模组页时，会下载缺失的缩略图。"
                : "已关闭：不再下载缩略图，已经存到本地的图片照旧显示。";
        }
        catch (Exception ex)
        {
            Status = $"保存缩略图开关失败：{ex.Message}";
        }
    }

    public string Version => _current?.Version ?? "—";

    public string DataRoot => _current?.DataRoot ?? "—";

    public string DatabasePath => _current?.DatabasePath ?? "—";

    public string LogDirectory => _current?.LogDirectory ?? "—";

    public string ProbeInterval => _current is null ? "—" : $"两次检查至少间隔 {_current.ProbeMinIntervalSeconds} 秒；单次最多 {_current.MaxProbesPerScan} 个物件";

    public string EvidenceInterval => _current is null ? "—" : $"下架判定需要两次有效证据，间隔 ≥ {_current.EvidenceIntervalHours} 小时";

    public string Theme => _theme.IsDark ? "深色" : "浅色";

    public string Status { get => _status; private set => SetProperty(ref _status, value); }

    public string Note => "这些值来自 appsettings.json；改动请直接编辑该文件后重启。界面不提供改配置的假按钮。";

    /// <summary>用 VACUUM INTO 做一次一致性快照，结果如实显示。</summary>
    public async Task BackupDatabaseAsync()
    {
        if (_backup is null)
        {
            return;
        }

        Status = "正在备份数据库…";
        try
        {
            var result = await Task.Run(() => _backup.Backup("user_initiated")).ConfigureAwait(true);
            Status = result.Success
                ? $"数据库已备份：{result.Path}（{Format.Size(result.SizeBytes)}）"
                : $"数据库备份失败：{result.Error}";
        }
        catch (Exception ex)
        {
            Status = $"数据库备份失败：{ex.Message}";
        }
    }

    private void OpenFolder(string path)
    {
        if (_shell is null)
        {
            return;
        }

        Status = _shell.TryOpenDirectory(path, out var error)
            ? $"已在资源管理器中打开：{path}"
            : $"打不开目录：{error}（{path}）";
    }

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        _current = _info.Get();
        if (_settings is not null)
        {
            _downloadThumbnails = await _settings
                .GetBoolAsync(SettingKeys.DownloadThumbnails, fallback: false, cancellationToken)
                .ConfigureAwait(true);
            OnPropertyChanged(nameof(DownloadThumbnails));
        }

        OnPropertyChanged(nameof(Version));
        OnPropertyChanged(nameof(DataRoot));
        OnPropertyChanged(nameof(DatabasePath));
        OnPropertyChanged(nameof(LogDirectory));
        OnPropertyChanged(nameof(ProbeInterval));
        OnPropertyChanged(nameof(EvidenceInterval));
        OnPropertyChanged(nameof(Theme));
    }
}
