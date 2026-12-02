using System.Windows;
using Swg.Presentation.Wpf.Infrastructure;

namespace Swg.Presentation.Wpf.Services;

/// <summary>
/// 主题切换：替换 App 资源里的第 0 项 token 字典，控件样式全部用 DynamicResource 引用。
/// 依据《06 技术架构》§14 与《04 UI 设计规范》§4：键名一致，切换不得重建窗口。
/// </summary>
public sealed class ThemeService : ObservableObject
{
    private const string DarkPath = "pack://application:,,,/Swg.Presentation.Wpf;component/Themes/Tokens.Dark.xaml";
    private const string LightPath = "pack://application:,,,/Swg.Presentation.Wpf;component/Themes/Tokens.Light.xaml";

    private bool _isDark = true;

    public bool IsDark
    {
        get => _isDark;
        set
        {
            if (SetProperty(ref _isDark, value))
            {
                Apply(value);
                OnPropertyChanged(nameof(ThemeLabel));
            }
        }
    }

    public string ThemeLabel => IsDark ? "深色" : "浅色";

    public event Action<bool>? ThemeApplied;

    public void Apply(bool dark)
    {
        var dict = new ResourceDictionary
        {
            Source = new Uri(dark ? DarkPath : LightPath, UriKind.Absolute),
        };

        var merged = global::System.Windows.Application.Current.Resources.MergedDictionaries;
        if (merged.Count == 0)
        {
            merged.Add(dict);
        }
        else
        {
            merged[0] = dict;
        }

        ThemeApplied?.Invoke(dark);
    }
}
