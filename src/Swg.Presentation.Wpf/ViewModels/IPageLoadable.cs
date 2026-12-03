namespace Swg.Presentation.Wpf.ViewModels;

/// <summary>需要在进入页面时读数据的 ViewModel 实现它，Shell 统一调用。</summary>
public interface IPageLoadable
{
    Task LoadAsync(CancellationToken cancellationToken = default);
}
