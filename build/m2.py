import pathlib

root = pathlib.Path('src/Swg.Presentation.Wpf')

p = root / 'ViewModels/ShellViewModel.cs'
s = p.read_text(encoding='utf-8')
s = s.replace('"games" => new GamesViewModel(_query, OpenGame),',
              '"games" => new GamesViewModel(_query, OpenGame, _protectionPolicy),')
s = s.replace('"mods" => new ModsViewModel(_query, _catalog, _logger),',
              '"mods" => new ModsViewModel(_query, _catalog, _logger, _protectionPolicy),')
p.write_text(s, encoding='utf-8', newline='\n')

p = root / 'ViewModels/ModsViewModel.cs'
s = p.read_text(encoding='utf-8')
s = s.replace('''    public ModsViewModel(ILibraryQuery query, WorkshopCatalogSync? catalog, IAppLogger? logger)''',
              '''    public ModsViewModel(
        ILibraryQuery query,
        WorkshopCatalogSync? catalog = null,
        IAppLogger? logger = null,
        IProtectionPolicy? protectionPolicy = null)''')
s = s.replace('''        _logger = logger;''', '''        _logger = logger;
        _protectionPolicy = protectionPolicy;''')
s = s.replace('''    private readonly IAppLogger? _logger;''', '''    private readonly IAppLogger? _logger;
    private readonly IProtectionPolicy? _protectionPolicy;''')
s = s.replace('''        foreach (var row in rows)
        {
            _all.Add(new ModRowViewModel(row));''', '''        var policySet = new Dictionary<string, bool>(StringComparer.Ordinal);
        if (_protectionPolicy is not null)
        {
            foreach (var pair in await _protectionPolicy.ListAsync(ProtectionPolicyScope.Mod, cancellationToken).ConfigureAwait(true))
            {
                policySet[pair.Key] = pair.Value;
            }
        }

        foreach (var row in rows)
        {
            _all.Add(new ModRowViewModel(row, policySet, _protectionPolicy));''')
p.write_text(s, encoding='utf-8', newline='\n')
print('ok')
