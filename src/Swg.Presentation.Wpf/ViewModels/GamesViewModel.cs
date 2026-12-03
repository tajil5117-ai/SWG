using System.Collections.ObjectModel;
using System.Windows.Input;
using Swg.Application.Abstractions;
using Swg.Presentation.Wpf.Infrastructure;

namespace Swg.Presentation.Wpf.ViewModels;

/// <summary>
/// 游戏页：本机装了哪些游戏、每个游戏有几个模组。
/// 点一行进模组管理，只显示这个 AppID 下的模组 —— 不改变任何数据，只是换个看法。
/// </summary>
public sealed class GamesViewModel : ObservableObject, IPageLoadable
{
    private readonly ILibraryQuery _query;
    private readonly Action<long, string>? _openGame;
    private bool _loaded;
    private bool _busy;
    private string _countText = "尚未加载";

    public GamesViewModel(ILibraryQuery query)
        : this(query, null)
    {
    }

    public GamesViewModel(ILibraryQuery query, Action<long, string>? openGame)
    {
        _query = query;
        _openGame = openGame;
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

    public string CountText { get => _countText; private set => SetProperty(ref _countText, value); }

    public bool IsBusy { get => _busy; private set => SetProperty(ref _busy, value); }

    public bool IsEmpty => Games.Count == 0;

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        IsBusy = true;
        try
        {
            var rows = await _query.ListGamesAsync(cancellationToken).ConfigureAwait(true);
            Games.Clear();
            foreach (var row in rows)
            {
                Games.Add(new GameRowViewModel(row));
            }

            CountText = Games.Count == 0
                ? "还没有读到已安装的游戏——先在扫描中心跑一次扫描。"
                : $"共 {Games.Count} 个已安装游戏，其中 {Games.Count(g => g.ModCount > 0)} 个有工坊模组。";
            OnPropertyChanged(nameof(IsEmpty));
            _loaded = true;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public Task EnsureLoadedAsync(CancellationToken cancellationToken = default)
        => _loaded ? Task.CompletedTask : LoadAsync(cancellationToken);
}

public sealed class GameRowViewModel(GameRow row)
{
    public long AppId => row.AppId;

    public string Name => row.Name;

    public string AppIdText => $"AppID {row.AppId}";

    public long ModCount => row.ModCount;

    public string ModCountText => row.ModCount == 0 ? "—" : $"{row.ModCount} 个模组";

    public string ProtectedText => row.ProtectedCount == 0 ? "—" : row.ProtectedCount.ToString();
    public string BackupText => row.BackupCount == 0 ? "—" : row.BackupCount.ToString();
    public string AttentionText => row.AttentionCount == 0 ? "—" : row.AttentionCount.ToString();
    public bool HasAttention => row.AttentionCount > 0;
    public bool HasMods => row.ModCount > 0;
}
