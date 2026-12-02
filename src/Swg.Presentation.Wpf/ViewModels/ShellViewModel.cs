using System.Collections.ObjectModel;
using System.Windows.Input;
using Swg.Presentation.Wpf.Infrastructure;
using Swg.Presentation.Wpf.Services;

namespace Swg.Presentation.Wpf.ViewModels;

public sealed class ShellViewModel : ObservableObject
{
    private NavItemViewModel _selectedItem;
    private PagePlaceholderViewModel _currentPage;
    private bool _isNavCollapsed;

    public ShellViewModel(ThemeService theme)
    {
        Theme = theme;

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

    public PagePlaceholderViewModel CurrentPage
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

    public string VersionLabel => "0.1.0 · P1 骨架";

    public string LibraryStatusLabel => "资料库：未检查";

    public void Select(NavItemViewModel item)
    {
        SelectedItem = item;
        CurrentPage = CreatePage(item);
    }

    private static PagePlaceholderViewModel CreatePage(NavItemViewModel item) => item.Key switch
    {
        "overview" => new("总览", "等待扫描结果：统计、需要关注、最近操作、快捷操作。",
            "P2 建页面骨架，P4 接入扫描数据后填充真实数值。"),
        "mods" => new("模组管理", "模组列表：文件状态 / 完整性 / 保护状态三维并列，各自独立。",
            "P3 接入 Steam 资料库与 ACF 解析；禁按名称合并、禁把硬链接当独立备份。"),
        "scan" => new("扫描中心", "快速扫描与完整扫描、进度、可取消、问题清单。",
            "P4 实现扫描任务；取消与中断状态必须如实保留。"),
        "protection" => new("保护中心", "硬链接保护状态与独立备份分区，两者分开展示。",
            "P5 建硬链接保护，P6 建独立备份。"),
        "restore" => new("恢复中心", "六步恢复向导：选对象 → 选来源 → 计划 → 确认 → 执行 → 验证。",
            "P7 实现；恢复成功与保护状态分别记录。"),
        "stats" => new("统计分析", "占用量、保护覆盖率、备份数量等趋势图。",
            "P8 实现；图表自绘，不引第三方图表库。"),
        "settings" => new("设置", "常规 / Steam 库 / 扫描 / 保护 / 备份 / 网络检查 / 数据库备份 / 外观 / 关于。",
            "P2 建静态表单，P3 起逐项接真实配置。"),
        "logs" => new("操作日志", "结构化操作记录：意图、结果、原因、是否需要处理。",
            "P4 起随业务落表；不记录敏感信息。"),
        _ => new(item.Title, "未定义页面。", "—"),
    };
}
