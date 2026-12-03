using System.Collections.ObjectModel;
using System.Windows.Input;
using Swg.Application.Abstractions;
using Swg.Application.Workshop;
using Swg.Presentation.Wpf.Infrastructure;

namespace Swg.Presentation.Wpf.ViewModels;

public sealed class ModsViewModel : ObservableObject
{
    private const int PageSize = 5000;

    private readonly ILibraryQuery _query;
    private readonly WorkshopCatalogSync? _catalog;
    private readonly IAppLogger? _logger;
    private readonly IProtectionPolicy? _protectionPolicy;

    private long? _appFilter;
    private string? _gameName;

    private readonly List<ModRowViewModel> _all = [];
    private bool _loaded;
    private bool _busy;
    private string _filter = "all";
    private string _search = string.Empty;
    private string _countText = "尚未加载";

    public ModsViewModel(
        ILibraryQuery query,
        WorkshopCatalogSync? catalog = null,
        IAppLogger? logger = null,
        IProtectionPolicy? protectionPolicy = null)
    {
        _query = query;
        _catalog = catalog;
        _logger = logger;
        _protectionPolicy = protectionPolicy;
        SyncWorkshopCommand = new RelayCommand(() => _ = SyncWorkshopAsync(), () => !_syncing);
    }

    public ObservableCollection<ModRowViewModel> Rows { get; } = [];

    private ModRowViewModel? _selectedRow;

    /// <summary>选中某一行才去查它的副本/保护/操作记录，不拖慢首屏。</summary>
    public ModRowViewModel? SelectedRow
    {
        get => _selectedRow;
        set
        {
            if (SetProperty(ref _selectedRow, value) && value is not null)
            {
                _ = value.LoadDetailAsync(_query);
            }
        }
    }

    public RelayCommand SyncWorkshopCommand { get; }

    private bool _syncing;
    private string _syncText = "工坊信息：未同步";

    public string SyncText
    {
        get => _syncText;
        private set => SetProperty(ref _syncText, value);
    }

    /// <summary>
    /// 只读：向 Steam 公开接口问名字/封面/可见性，写进本地缓存供展示。
    /// 拿不到就是拿不到，不写六维状态、不当作下架。
    /// </summary>
    public async Task SyncWorkshopAsync()
    {
        if (_catalog is null || _syncing)
        {
            return;
        }

        _syncing = true;
        SyncWorkshopCommand.RaiseCanExecuteChanged();
        SyncText = "工坊信息：同步中…";
        try
        {
            var summary = await _catalog.SyncAsync(appId: 0, limit: 200).ConfigureAwait(true);
            SyncText = summary.Requested == 0
                ? "工坊信息：都是新的，没有要同步的"
                : $"工坊信息：查了 {summary.Requested} 条，拿到 {summary.Found}，查不到 {summary.NotFound}，失败 {summary.Failed}";
            _logger?.Info("ui.workshop.sync", SyncText);
            _loaded = false;
            await EnsureLoadedAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            SyncText = "工坊信息：同步失败，原因见日志";
            _logger?.Error("ui.workshop.sync", "工坊信息同步失败", ex);
        }
        finally
        {
            _syncing = false;
            SyncWorkshopCommand.RaiseCanExecuteChanged();
        }
    }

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

    /// <summary>自检用：选中第一行并等它的明细查完。</summary>
    public async Task<ModRowViewModel?> SelectFirstAsync(CancellationToken cancellationToken = default)
    {
        await EnsureLoadedAsync(cancellationToken).ConfigureAwait(true);
        var first = Rows.FirstOrDefault();
        if (first is null)
        {
            return null;
        }

        SelectedRow = first;
        await first.LoadDetailAsync(_query, cancellationToken).ConfigureAwait(true);
        return first;
    }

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

            var policySet = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (_protectionPolicy is not null)
            {
                foreach (var pair in await _protectionPolicy.ListAsync(ProtectionPolicyScope.Mod, cancellationToken).ConfigureAwait(true))
                {
                    policySet[pair.Key] = pair.Value;
                }
            }

            foreach (var row in await _query.ListModsAsync(PageSize, 0, cancellationToken).ConfigureAwait(true))
            {
                _all.Add(new ModRowViewModel(row, policySet, _protectionPolicy));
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
