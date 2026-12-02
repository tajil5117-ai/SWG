namespace Swg.Presentation.Wpf.ViewModels;

/// <summary>
/// P1 阶段的页面占位。明确写出"尚未实现"，不得用假数据或空转按钮伪装完成。
/// </summary>
public sealed class PagePlaceholderViewModel
{
    public PagePlaceholderViewModel(string title, string summary, string plan)
    {
        Title = title;
        Summary = summary;
        Plan = plan;
    }

    public string Title { get; }

    public string Summary { get; }

    public string Plan { get; }
}
