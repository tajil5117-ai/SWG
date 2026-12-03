using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Swg.Application.Abstractions;
using Swg.Application.Games;
using Swg.Presentation.Wpf.Infrastructure;

namespace Swg.Presentation.Wpf.ViewModels;

/// <summary>
/// 游戏页：本机装了哪些游戏、每个游戏有几个模组、玩了多久。
/// 排序只换顺序，不动数据；点一行进模组管理按 AppID 过滤。
/// </summary>
public sealed class GamesViewModel : ObservableObject, IPageLoadable
{
    private readonly ILibraryQuery _query;
    private readonly Action<long, string>? _openGame;
    private readonly IProtectionPolicy? _policy;
    private readonly Dictionary<string, bool> _policySet = new(StringComparer.Ordinal);
    private readonly Func<long, bool> _getPolicy;
    private readonly Action<long, bool> _setPolicy;
    private readonly List<GameRow> _rows = [];
    private bool _loaded;
    private bool _busy;
    private string _countText = "尚未加载";
    private string _selectedSort = "lastPlayed";

    public GamesViewModel(ILibraryQuery query)
        : this(query, null)
    {
    }

    public GamesViewModel(ILibraryQuery query, Action<long, string>? openGame, IProtectionPolicy? protectionPolicy = null)
    {
        _query = query;
        _openGame = openGame;
        _policy = protectionPolicy;
        _getPolicy = appId =>
            !_policySet.TryGetValue(appId.ToString(System.Globalization.CultureInfo.InvariantCulture), out var enabled) || enabled;
        _setPolicy = (appId, enabled) =>
        {
            var key = appId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            _policySet[key] = enabled;
            if (_policy is not null)
            {
                _ = Task.Run(() => _policy.SetAsync(ProtectionPolicyScope.Game, key, enabled));
            }
        };
        OpenCommand = new RelayCommand(parameter =>
        {
            if (parameter is GameRowViewModel row)
            {
                _openGame?.Invoke(row.AppId, row.Name);
            }
        });
    }

    public ObservableCollection<GameRowViewModel> Games { get; } = [];

    public ICommand OpenCommand { get; }

    /// <summary>排序项：值 → 中文。第一项是默认（最近玩的在前）。</summary>
    public IReadOnlyList<SortOption> SortOptions { get; } =
    [
        new("lastPlayed", "最近游玩"),
        new("playtime", "游玩时长"),
        new("size", "占用大小"),
        new("name", "名称"),
        new("mods", "模组数量"),
    ];

    public string SelectedSort
    {
        get => _selectedSort;
        set
        {
            if (SetProperty(ref _selectedSort, value))
            {
                ApplySort();
            }
        }
    }

    public string CountText { get => _countText; private set => SetProperty(ref _countText, value); }

    public bool IsBusy { get => _busy; private set => SetProperty(ref _busy, value); }

    public bool IsEmpty => Games.Count == 0;

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        IsBusy = true;
        try
        {
            _rows.Clear();
            _rows.AddRange(await _query.ListGamesAsync(cancellationToken).ConfigureAwait(true));
            await LoadPolicyAsync().ConfigureAwait(true);
            ApplySort();
            _loaded = true;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public Task EnsureLoadedAsync(CancellationToken cancellationToken = default)
        => _loaded ? Task.CompletedTask : LoadAsync(cancellationToken);

    private async Task LoadPolicyAsync()
    {
        if (_policy is null)
        {
            return;
        }

        var stored = await _policy.ListAsync(ProtectionPolicyScope.Game).ConfigureAwait(true);
        foreach (var pair in stored)
        {
            _policySet[pair.Key] = pair.Value;
        }
    }

    private void ApplySort()
    {
        var sort = SelectedSort switch
        {
            "playtime" => GameSort.Playtime,
            "size" => GameSort.Size,
            "name" => GameSort.Name,
            "mods" => GameSort.ModCount,
            _ => GameSort.LastPlayed,
        };

        var sorted = GameSorter.Sort(_rows, sort);
        Games.Clear();
        foreach (var row in sorted)
        {
            Games.Add(new GameRowViewModel(row, appId => _getPolicy(appId), (appId, enabled) => _setPolicy(appId, enabled ?? true)));
        }

        CountText = _rows.Count == 0
            ? "还没有读到已安装的游戏——先在扫描中心跑一次扫描。"
            : $"共 {_rows.Count} 个已安装游戏，其中 {_rows.Count(g => g.ModCount > 0)} 个有工坊模组。当前按「{SortOptions.First(o => o.Key == SelectedSort).Label}」排序。";
        OnPropertyChanged(nameof(IsEmpty));
    }
}

public sealed record SortOption(string Key, string Label);

public sealed class GameRowViewModel(GameRow row, Func<long, bool?>? policy = null, Action<long, bool?>? setPolicy = null) : ObservableObject
{
    /// <summary>true=跟随默认（允许）；false=这个游戏不自动建保护。</summary>
    public bool AutoProtect
    {
        get => policy?.Invoke(row.AppId) ?? true;
        set
        {
            setPolicy?.Invoke(row.AppId, value);
            OnPropertyChanged();
        }
    }

    public long AppId => row.AppId;

    public string Name => row.Name;

    public string AppIdText => $"AppID {row.AppId}";

    public long ModCount => row.ModCount;

    public string ModCountText => row.ModCount == 0 ? "—" : row.ModCount.ToString("N0", CultureInfo.CurrentCulture);

    public string ProtectedText => row.ProtectedCount == 0 ? "—" : row.ProtectedCount.ToString(CultureInfo.CurrentCulture);
    public string BackupText => row.BackupCount == 0 ? "—" : row.BackupCount.ToString(CultureInfo.CurrentCulture);
    public string AttentionText => row.AttentionCount == 0 ? "—" : row.AttentionCount.ToString(CultureInfo.CurrentCulture);
    public bool HasMods => row.ModCount > 0;

    /// <summary>游玩时长按小时显示，不到 1 小时显示分钟；读不到就"—"而不是 0。</summary>
    public string PlaytimeText => row.PlaytimeMinutes switch
    {
        null => "—",
        < 60 => $"{row.PlaytimeMinutes} 分钟",
        _ => $"{row.PlaytimeMinutes.Value / 60.0:0.#} 小时",
    };

    public string LastPlayedText => row.LastPlayed is { } last
        ? last.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.CurrentCulture)
        : "—";

    public string SizeText => row.SizeBytes is { } bytes and > 0
        ? FormatSize(bytes)
        : "—";

    private ImageSource? _cover;
    private bool _coverLoaded;

    /// <summary>1:1 封面：竖版库图按 UniformToFill 裁成正方形，文件坏了就退回占位块。只解码一次。</summary>
    public ImageSource? Cover
    {
        get
        {
            if (!_coverLoaded)
            {
                _coverLoaded = true;
                _cover = LoadCover();
            }

            return _cover;
        }
    }

    private ImageSource? LoadCover()
    {
        {
            if (string.IsNullOrEmpty(row.CoverPath))
            {
                return null;
            }

            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                image.DecodePixelWidth = 128;
                image.UriSource = new Uri(row.CoverPath);
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch (Exception exception) when (exception is IOException or NotSupportedException or ArgumentException)
            {
                return null;
            }
        }
    }

    public bool HasCover => Cover is not null;

    /// <summary>没有封面时画一个带首字母的方块，不留空洞、也不假装有图。</summary>
    public string Initial => string.IsNullOrWhiteSpace(row.Name) ? "?" : row.Name[..1].ToUpperInvariant();

    private static string FormatSize(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return $"{value:0.#} {units[unit]}";
    }
}
