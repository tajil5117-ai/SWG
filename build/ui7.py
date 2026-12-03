import pathlib

p = pathlib.Path('src/Swg.Presentation.Wpf/ViewModels/ScansViewModel.cs')
s = p.read_text(encoding='utf-8')
s = s.replace('''    public ScansViewModel(ILibraryQuery query, LibraryScanService scan, IScanSessionStore sessions, IClock clock)
    {
        _query = query;
        _scan = scan;
        _sessions = sessions;''','''    private readonly IProtectionTimingStore? _timing;

    public ScansViewModel(ILibraryQuery query, LibraryScanService scan, IScanSessionStore sessions, IClock clock, IProtectionTimingStore? timing = null)
    {
        _query = query;
        _scan = scan;
        _sessions = sessions;
        _timing = timing;''')
s = s.replace('''            if (_timing is not null)
            {
            }''', '')
# 在 LoadAsync 里刷新预估文案
s = s.replace('''    public async Task LoadAsync''','''    private async Task RefreshEstimateAsync()
    {
        if (_timing is null)
        {
            return;
        }

        var perMod = await _timing.GetSecondsPerModAsync().ConfigureAwait(true);
        EstimateText = perMod is null
            ? "自动保护耗时：还没有实测数据，第一次跑完会给预估。"
            : $"自动保护耗时：按上次实测每个模组约 {perMod:0.0} 秒（文件多的大模组会更慢）。";
    }

    public async Task LoadAsync''')
p.write_text(s, encoding='utf-8', newline='\n')

p = pathlib.Path('src/Swg.Presentation.Wpf/ViewModels/ShellViewModel.cs')
s = p.read_text(encoding='utf-8')
s = s.replace('''        IDatabaseBackupService dbBackup,
        IShellLauncher shell)''','''        IDatabaseBackupService dbBackup,
        IShellLauncher shell,
        IProtectionTimingStore? protectionTiming = null)''')
s = s.replace('''        _shell = shell;''','''        _shell = shell;
        _protectionTiming = protectionTiming;''')
s = s.replace('''    private readonly IAppLogger _logger;''','''    private readonly IAppLogger _logger;
    private readonly IProtectionTimingStore? _protectionTiming;''')
s = s.replace('new ScansViewModel(_query, _scan, _sessions, _clock)', 'new ScansViewModel(_query, _scan, _sessions, _clock, _protectionTiming)')
p.write_text(s, encoding='utf-8', newline='\n')
print('ok')
