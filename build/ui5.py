import pathlib
p = pathlib.Path('src/Swg.Presentation.Wpf/ViewModels/GamesViewModel.cs')
s = p.read_text(encoding='utf-8')
s = s.replace('''                await LoadPolicyAsync().ConfigureAwait(true);
        ApplySort();''', '''                ApplySort();''')
s = s.replace('''    private async Task LoadAsync(CancellationToken cancellationToken)''', '''    private async Task LoadAsync(CancellationToken cancellationToken)''')
# 在 LoadAsync 内的 ApplySort 前插入（只处理第一次出现于 LoadAsync 之后的位置）
idx = s.index('private async Task LoadAsync')
head, tail = s[:idx], s[idx:]
tail = tail.replace('''        ApplySort();''', '''        await LoadPolicyAsync().ConfigureAwait(true);
        ApplySort();''', 1)
p.write_text(head + tail, encoding='utf-8', newline='\n')
print('ok')
