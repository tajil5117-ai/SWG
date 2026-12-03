import pathlib, re

# ---------- GamesViewModel：每行一个"不自动保护"的三态开关 ----------
p = pathlib.Path('src/Swg.Presentation.Wpf/ViewModels/GamesViewModel.cs')
s = p.read_text(encoding='utf-8')

s = s.replace(
'''public sealed class GameRowViewModel(GameRow row)
{''',
'''public sealed class GameRowViewModel(GameRow row, Func<long, bool?>? policy = null, Action<long, bool?>? setPolicy = null) : ObservableObject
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
''')

# 传给行的构造参数
s = s.replace('new GameRowViewModel(row)', 'new GameRowViewModel(row, policy, setPolicy)')

# 类字段与构造：追加策略依赖
s = s.replace('''    public GamesViewModel(ILibraryQuery query, Action<long, string>? openGame)''',
'''    public GamesViewModel(ILibraryQuery query, Action<long, string>? openGame, IProtectionPolicy? protectionPolicy = null)''')
p.write_text(s, encoding='utf-8', newline='\n')
print('games vm staged')
