using Swg.Presentation.Wpf.Infrastructure;

namespace Swg.Presentation.Wpf.ViewModels;

/// <summary>
/// 导航项。Glyph 使用 Segoe MDL2 Assets 字形；Badge 为空表示无徽标。
/// 徽标只承载"需要处理的数量"，不承载健康度之类的综合分。
/// </summary>
public sealed class NavItemViewModel : ObservableObject
{
    private string _badge = string.Empty;

    public NavItemViewModel(string key, string title, string glyph)
    {
        Key = key;
        Title = title;
        Glyph = glyph;
    }

    public string Key { get; }

    public string Title { get; }

    public string Glyph { get; }

    public string Badge
    {
        get => _badge;
        set => SetProperty(ref _badge, value);
    }
}
