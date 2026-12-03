using System.Collections.ObjectModel;
using System.Windows.Input;
using Swg.Application.Abstractions;
using Swg.Presentation.Wpf.Infrastructure;
using Swg.Presentation.Wpf.Services;

namespace Swg.Presentation.Wpf.ViewModels;

public sealed class ShellViewModel : ObservableObject
{
    private readonly ILibraryQuery _query;

    private readonly IClock _clock;

    private NavItemViewModel _selectedItem;
    private object _currentPage;
    private bool _isNavCollapsed;

    public ShellViewModel(ThemeService theme, ILibraryQuery query, IClock clock)
    {
        Theme = theme;
        _query = query;
        _clock = clock;

        NavItems = new ObservableCollection<NavItemViewModel>
        {
            new("overview", "总览", "\uE80F"),
            new("mods", "模组管理", "\uE8B7"),
            new("scan", "扫描中心", "\uE721"),
            new("protection", "保护中心", "\uE72E"),
            new("restore", "恢复中心", "\uE81C"),
            new("stats", "统计分析", "\uE9D2"),
            new("settings", "设置", "\uE713"),
            new("logs", "操作日志", "\uE7C3"),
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

    public string VersionLabel => "0.1.0 · P9 界面接线";

    public string LibraryStatusLabel => "资料库：未检查";

    public void Select(NavItemViewModel item)
    {
        SelectedItem = item;
        CurrentPage = CreatePage(item);
        _ = LoadCurrentAsync();
    }

    public void SelectByKey(string key)
    {
        var item = NavItems.FirstOrDefault(candidate => candidate.Key == key);
        if (item is not null)
        {
            Select(item);
        }
    }

    /// <summary>当前页需要的数据。加载失败不改状态、不假装成功。</summary>
    public async Task LoadCurrentAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            switch (CurrentPage)
            {
                case OverviewViewModel overview:
                    await overview.EnsureLoadedAsync(cancellationToken).ConfigureAwait(true);
                    break;
                case ModsViewModel mods:
                    await mods.EnsureLoadedAsync(cancellationToken).ConfigureAwait(true);
                    break;
            }
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
        }
    }

    private object CreatePage(NavItemViewModel item) => item.Key switch
    {
        "overview" => new OverviewViewModel(_query, _clock),
        "mods" => new ModsViewModel(_query),
        "scan" => new PagePlaceholderViewModel("扫描中心", "快速扫描与完整扫描、进度、可取消、问题清单。",
            "P4 实现扫描任务；取消与中断状态必须如实保留。"),
        "protection" => new PagePlaceholderViewModel("保护中心", "硬链接保护状态与独立备份分区，两者分开展示。",
            "P5 建硬链接保护，P6 建独立备份。"),
        "restore" => new PagePlaceholderViewModel("恢复中心", "六步恢复向导：选对象 → 选来源 → 计划 → 确认 → 执行 → 验证。",
            "P7 实现；恢复成功与保护状态分别记录。"),
        "stats" => new PagePlaceholderViewModel("统计分析", "占用量、保护覆盖率、备份数量等趋势图。",
            "P8 实现；图表自绘，不引第三方图表库。"),
        "settings" => new PagePlaceholderViewModel("设置", "常规 / Steam 库 / 扫描 / 保护 / 备份 / 网络检查 / 数据库备份 / 外观 / 关于。",
            "P2 建静态表单，P3 起逐项接真实配置。"),
        "logs" => new PagePlaceholderViewModel("操作日志", "结构化操作记录：意图、结果、原因、是否需要处理。",
            "P4 起随业务落表；不记录敏感信息。"),
        _ => new PagePlaceholderViewModel(item.Title, "未定义页面。", "—"),
    };
}
