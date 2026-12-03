using System.Windows;
using System.Windows.Input;
using Swg.Application.Abstractions;
using Swg.Presentation.Wpf.Infrastructure;

namespace Swg.Presentation.Wpf.ViewModels;

/// <summary>
/// 关于页：只写确定的信息——仓库地址、作者、版本、许可取向。
/// 链接统一走 IShellLauncher，打不开就把原因写在状态行上，不假装成功。
/// </summary>
public sealed class AboutViewModel : ObservableObject, IPageLoadable
{
    /// <summary>公开仓库地址；这个项目就发在这里。</summary>
    public const string RepositoryUrl = "https://github.com/tajil5117-ai/SWG";

    public const string ReleasesUrl = RepositoryUrl + "/releases";

    public const string IssuesUrl = RepositoryUrl + "/issues";

    private readonly IRuntimeInfoProvider? _info;
    private readonly IShellLauncher? _shell;
    private string _status = "点下面的按钮用系统浏览器打开项目主页。";
    private string _version = "0.1.0";

    public AboutViewModel(IRuntimeInfoProvider? info = null, IShellLauncher? shell = null)
    {
        _info = info;
        _shell = shell;
        OpenRepositoryCommand = new RelayCommand(_ => Open(RepositoryUrl));
        OpenReleasesCommand = new RelayCommand(_ => Open(ReleasesUrl));
        OpenIssuesCommand = new RelayCommand(_ => Open(IssuesUrl));
        CopyVersionCommand = new RelayCommand(_ => CopyVersion());
    }

    public ICommand OpenRepositoryCommand { get; }

    public ICommand OpenReleasesCommand { get; }

    public ICommand OpenIssuesCommand { get; }

    public ICommand CopyVersionCommand { get; }

    public string AppName => "Steam Workshop Guardian";

    public string ShortName => "SWG";

    /// <summary>作者署名。</summary>
    public string Author => "tajil5117-ai";

    public string AuthorUrl => "https://github.com/tajil5117-ai";

    public string Repository => RepositoryUrl;

    public string Releases => ReleasesUrl;

    public string Issues => IssuesUrl;

    public string Tagline => "本地优先的 Steam 创意工坊模组保护工具";

    public string Intro =>
        "把订过的模组在本地留一份可用的副本：作者删了、下架了、你自己手滑了，都还能装回去。" +
        "扫描只读，保护不删原文件，恢复失败不会覆盖可用的目标。";

    public string TechStack => ".NET 10 · WPF · MVVM · SQLite · 自包含 x64 单文件";

    public string License => "仓库未附开源许可证：代码公开可读，复用前请开 issue 说明用途。";

    public string Status
    {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    public string Version
    {
        get => _version;
        private set => SetProperty(ref _version, value);
    }

    public void Load()
    {
        if (_info is not null)
        {
            Version = _info.Get().Version;
        }

        OnPropertyChanged(nameof(Version));
    }

    public Task LoadAsync(CancellationToken cancellationToken = default)
    {
        Load();
        return Task.CompletedTask;
    }

    private void Open(string url)
    {
        if (_shell is null)
        {
            Status = "打不开浏览器：当前没有可用的外壳启动器。";
            return;
        }

        Status = _shell.TryOpenUrl(url, out var error)
            ? $"已在浏览器中打开：{url}"
            : $"打不开链接：{error}（{url}）";
    }

    private void CopyVersion()
    {
        var text = $"SWG {Version}\n{Repository}";
        try
        {
            Clipboard.SetText(text);
            Status = "版本信息已复制到剪贴板。";
        }
        catch (Exception ex)
        {
            Status = $"复制失败：{ex.Message}";
        }
    }
}
