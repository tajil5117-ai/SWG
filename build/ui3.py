import pathlib

p = pathlib.Path('src/Swg.Presentation.Wpf/ViewModels/GamesViewModel.cs')
s = p.read_text(encoding='utf-8')

s = s.replace('''    public GamesViewModel(ILibraryQuery query, Action<long, string>? openGame, IProtectionPolicy? protectionPolicy = null)
    {
        _query = query;
        _openGame = openGame;''','''    public GamesViewModel(ILibraryQuery query, Action<long, string>? openGame, IProtectionPolicy? protectionPolicy = null)
    {
        _query = query;
        _openGame = openGame;
        _policy = protectionPolicy;
        _getPolicy = appId => _policy is null ? true : !_policySet.ContainsKey(appId.ToString(System.Globalization.CultureInfo.InvariantCulture))
            ? true
            : _policySet[appId.ToString(System.Globalization.CultureInfo.InvariantCulture)];
        _setPolicy = (appId, enabled) =>
        {
            var key = appId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            _policySet[key] = enabled;
            if (_policy is not null)
            {
                _ = Task.Run(() => _policy.SetAsync(ProtectionPolicyScope.Game, key, enabled));
            }
        };''')

s = s.replace('''    private readonly Action<long, string>? _openGame;''','''    private readonly Action<long, string>? _openGame;
    private readonly IProtectionPolicy? _policy;
    private readonly Dictionary<string, bool> _policySet = new(StringComparer.Ordinal);
    private readonly Func<long, bool> _getPolicy;
    private readonly Action<long, bool> _setPolicy;''')

s = s.replace('new GameRowViewModel(row, policy, setPolicy)', 'new GameRowViewModel(row, appId => _getPolicy(appId), (appId, enabled) => _setPolicy(appId, enabled ?? true))')

# 加载时把已存策略读进内存，界面才不会显示错误状态
s = s.replace('''    private void ApplySort()''','''    private async Task LoadPolicyAsync()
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

    private void ApplySort()''')
p.write_text(s, encoding='utf-8', newline='\n')
print('ok')
