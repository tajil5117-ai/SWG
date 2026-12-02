using System.Collections.ObjectModel;
using System.Windows.Input;
using Swg.Desktop.Infrastructure;
using Swg.Desktop.Services;

namespace Swg.Desktop.ViewModels;

public sealed class NavItem : ObservableObject
{
    private bool _isSelected;

    public string Key { get; init; } = "";
    public string Title { get; init; } = "";
    public string Glyph { get; init; } = "";
    public string Badge { get; init; } = "";
    public object? Page { get; init; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

public sealed class ShellViewModel : ObservableObject
{
    private NavItem? _selectedNav;
    private object? _currentPage;

    public ShellViewModel() : this(new ThemeService())
    {
    }

    public ShellViewModel(ThemeService theme)
    {
        Theme = theme;

        var overview = new OverviewViewModel();
        var mods = new ModsViewModel();
        var scan = new ScanViewModel();

        NavItems = new ObservableCollection<NavItem>
        {
            new() { Key = "overview", Title = "总览", Glyph = "\uE80F", Page = overview },
            new() { Key = "mods", Title = "模组管理", Glyph = "\uE8B7", Page = mods },
            new() { Key = "scan", Title = "扫描中心", Glyph = "\uE721", Page = scan, Badge = "8" },
            new() { Key = "protect", Title = "保护中心", Glyph = "\uE72E", Page = new PlaceholderViewModel("保护中心", "定义基线、配额与保护策略。本阶段仅验证 shell 与视觉，页面内容为占位。") },
            new() { Key = "restore", Title = "恢复中心", Glyph = "\uE777", Page = new PlaceholderViewModel("恢复中心", "从基线或镜像副本还原模组。本阶段仅验证 shell 与视觉。") },
            new() { Key = "stats", Title = "统计分析", Glyph = "\uE9D9", Page = new PlaceholderViewModel("统计分析", "体积分布、改动趋势、异常来源统计。本阶段仅验证 shell 与视觉。") },
            new() { Key = "logs", Title = "操作日志", Glyph = "\uE81C", Page = new PlaceholderViewModel("操作日志", "全量操作审计，支持按时间与对象过滤。本阶段仅验证 shell 与视觉。") },
            new() { Key = "settings", Title = "设置", Glyph = "\uE713", Page = new PlaceholderViewModel("设置", "扫描策略、资料库路径、外观与通知。本阶段仅验证 shell 与视觉。") }
        };

        ToggleThemeCommand = new RelayCommand(() => Theme.IsDark = !Theme.IsDark);
        SelectCommand = new RelayCommand(p =>
        {
            if (p is NavItem item) Select(item);
        });

        Select(NavItems[0]);
    }

    public ThemeService Theme { get; }
    public ObservableCollection<NavItem> NavItems { get; }
    public ICommand ToggleThemeCommand { get; }
    public ICommand SelectCommand { get; }

    public NavItem? SelectedNav
    {
        get => _selectedNav;
        private set => SetProperty(ref _selectedNav, value);
    }

    public object? CurrentPage
    {
        get => _currentPage;
        private set => SetProperty(ref _currentPage, value);
    }

    public void Select(NavItem item)
    {
        foreach (var nav in NavItems) nav.IsSelected = ReferenceEquals(nav, item);
        SelectedNav = item;
        CurrentPage = item.Page;
    }
}

public sealed class PlaceholderViewModel
{
    public PlaceholderViewModel(string title, string description)
    {
        Title = title;
        Description = description;
    }

    public string Title { get; }
    public string Description { get; }
}
