import pathlib

# Shell: 把策略传给游戏页与模组页
p = pathlib.Path('src/Swg.Presentation.Wpf/ViewModels/ShellViewModel.cs')
s = p.read_text(encoding='utf-8')
s = s.replace('''        IProtectionTimingStore? protectionTiming = null)''','''        IProtectionTimingStore? protectionTiming = null,
        IProtectionPolicy? protectionPolicy = null)''')
s = s.replace('''        _protectionTiming = protectionTiming;''','''        _protectionTiming = protectionTiming;
        _protectionPolicy = protectionPolicy;''')
s = s.replace('''    private readonly IProtectionTimingStore? _protectionTiming;''','''    private readonly IProtectionTimingStore? _protectionTiming;
    private readonly IProtectionPolicy? _protectionPolicy;''')
s = s.replace('new GamesViewModel(_query', 'new GamesViewModel(_query')  # 保持原样，下面单独处理
p.write_text(s, encoding='utf-8', newline='\n')
print('shell ok')
