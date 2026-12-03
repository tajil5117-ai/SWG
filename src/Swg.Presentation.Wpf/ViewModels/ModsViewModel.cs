using System.Collections.ObjectModel;
using System.Windows.Input;
using Swg.Application.Abstractions;
using Swg.Presentation.Wpf.Infrastructure;

namespace Swg.Presentation.Wpf.ViewModels;

public sealed class ModsViewModel(ILibraryQuery query) : ObservableObject
{
    private const int PageSize = 5000;

    private long? _appFilter;
    private string? _gameName;

    private readonly List<ModRowViewModel> _all = [];
    private bool _loaded;
    private bool _busy;
    private string _filter = "all";
    private string _search = string.Empty;
    private string _countText = "尚未加载";

    public ObservableCollection<ModRowViewModel> Rows { get; } = [];

    public string Search
    {
        get => _search;
        set
        {
            if (SetProperty(ref _search, value))
            {
                ApplyFilter();
            }
        }
    }

    public string Filter
    {
        get => _filter;
        set
        {
            if (SetProperty(ref _filter, value))
            {
                ApplyFilter();
            }
        }
    }

    public string CountText { get => _countText; private set => SetProperty(ref _countText, value); }

    public string? GameName => _gameName;

    public bool HasGameFilter => _appFilter is not null;

    public string GameFilterText => _appFilter is null
        ? string.Empty
        : $"只看「{_gameName}」（AppID {_appFilter}）";

    public ICommand ClearGameCommand => new RelayCommand(() =>
    {
        _appFilter = null;
        _gameName = null;
        OnPropertyChanged(nameof(HasGameFilter));
        OnPropertyChanged(nameof(GameFilterText));
        ApplyFilter();
    });

    /// <summary>从游戏页跳进来：只显示这个游戏的模组。不清库、不改档，纯过滤。</summary>
    public void SetGame(long appId, string name)
    {
        _appFilter = appId;
        _gameName = name;
        OnPropertyChanged(nameof(HasGameFilter));
        OnPropertyChanged(nameof(GameFilterText));
        ApplyFilter();
    }

    public bool IsBusy { get => _busy; private set => SetProperty(ref _busy, value); }

    public async Task EnsureLoadedAsync(CancellationToken cancellationToken = default)
    {
        if (_loaded)
        {
            return;
        }

        IsBusy = true;
        try
        {
            _all.Clear();
            foreach (var row in await query.ListModsAsync(PageSize, 0, cancellationToken).ConfigureAwait(true))
            {
                _all.Add(new ModRowViewModel(row));
            }

            _loaded = true;
            ApplyFilter();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ApplyFilter()
    {
        // 从游戏页进来时先按 AppID 收窄，再叠加筛选与搜索；不改变"已加载"总数。
        var scoped = _appFilter is null
            ? _all
            : _all.Where(row => row.AppId == _appFilter).ToList();
        var filtered = scoped.Where(row => row.Matches(_filter, _search)).ToList();
        Rows.Clear();
        foreach (var row in filtered)
        {
            Rows.Add(row);
        }

        CountText = _all.Count == 0
            ? "资料库是空的"
            : _appFilter is null
                ? $"显示 {filtered.Count} / 已加载 {_all.Count} 个模组"
                : $"「{_gameName}」下显示 {filtered.Count} / 共 {scoped.Count} 个模组";
    }
}
