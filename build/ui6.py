import pathlib
p = pathlib.Path('src/Swg.Presentation.Wpf/ViewModels/GamesViewModel.cs')
s = p.read_text(encoding='utf-8')
s = s.replace('''                await LoadPolicyAsync().ConfigureAwait(true);
        ApplySort();''', '''                ApplySort();''')
s = s.replace('''            _rows.AddRange(await _query.ListGamesAsync(cancellationToken).ConfigureAwait(true));
            ApplySort();''', '''            _rows.AddRange(await _query.ListGamesAsync(cancellationToken).ConfigureAwait(true));
            await LoadPolicyAsync().ConfigureAwait(true);
            ApplySort();''')
p.write_text(s, encoding='utf-8', newline='\n')
print('ok')
