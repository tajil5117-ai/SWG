using System.Windows;
using Swg.Desktop.Infrastructure;

namespace Swg.Desktop.Services;

/// <summary>主题切换：替换 App 资源里的 token 字典（第 0 项），控件样式全部用 DynamicResource 引用。</summary>
public sealed class ThemeService : ObservableObject
{
    private const string DarkPath = "Themes/Tokens.Dark.xaml";
    private const string LightPath = "Themes/Tokens.Light.xaml";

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

    /// <summary>主题真正切换之后触发，供窗口做 DWM 标题栏 / 圆角等原生外观同步。</summary>
    public event Action<bool>? ThemeApplied;

    public void Apply(bool dark)
    {
        var dict = new ResourceDictionary
        {
            Source = new Uri(dark ? DarkPath : LightPath, UriKind.Relative)
        };

        var merged = Application.Current.Resources.MergedDictionaries;
        if (merged.Count == 0) merged.Add(dict);
        else merged[0] = dict;

        ThemeApplied?.Invoke(dark);
    }
}
