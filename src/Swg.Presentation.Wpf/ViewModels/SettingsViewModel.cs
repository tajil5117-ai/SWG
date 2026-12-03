using System.Windows.Input;
using Swg.Application.Abstractions;
using Swg.Presentation.Wpf.Infrastructure;
using Swg.Presentation.Wpf.Services;

namespace Swg.Presentation.Wpf.ViewModels;

public sealed class SettingsViewModel : ObservableObject, IPageLoadable
{
    private readonly IRuntimeInfoProvider _info;
    private readonly ThemeService _theme;
    private RuntimeInfo? _current;

    public SettingsViewModel(IRuntimeInfoProvider info, ThemeService theme)
    {
        _info = info;
        _theme = theme;
        ToggleThemeCommand = new RelayCommand(p => theme.IsDark = p is not true);
    }

    public ICommand ToggleThemeCommand { get; }

    public string Version => _current?.Version ?? "—";

    public string DataRoot => _current?.DataRoot ?? "—";

    public string DatabasePath => _current?.DatabasePath ?? "—";

    public string LogDirectory => _current?.LogDirectory ?? "—";

    public string ProbeInterval => _current is null ? "—" : $"两次检查至少间隔 {_current.ProbeMinIntervalSeconds} 秒；单次最多 {_current.MaxProbesPerScan} 个物件";

    public string EvidenceInterval => _current is null ? "—" : $"下架判定需要两次有效证据，间隔 ≥ {_current.EvidenceIntervalHours} 小时";

    public string Theme => _theme.IsDark ? "深色" : "浅色";

    public string Note => "这些值来自 appsettings.json；改动请直接编辑该文件后重启。界面不提供改配置的假按钮。";

    public Task LoadAsync(CancellationToken cancellationToken = default)
    {
        _current = _info.Get();
        OnPropertyChanged(nameof(Version));
        OnPropertyChanged(nameof(DataRoot));
        OnPropertyChanged(nameof(DatabasePath));
        OnPropertyChanged(nameof(LogDirectory));
        OnPropertyChanged(nameof(ProbeInterval));
        OnPropertyChanged(nameof(EvidenceInterval));
        return Task.CompletedTask;
    }
}
