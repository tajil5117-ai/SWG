import pathlib
p=pathlib.Path('src/Swg.Application/Library/LibraryScanService.cs')
s=p.read_text(encoding='utf-8')
s=s.replace('''            protectedCount,
            protectFailed,
            autoProtectLimit);''','''            protectedCount,
            protectFailed,
            skippedByPolicy,
            _timing is null || !autoProtect ? null : null);''')
p.write_text(s,encoding='utf-8',newline='\n')
