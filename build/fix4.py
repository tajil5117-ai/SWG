import pathlib,re
p=pathlib.Path('tests/Swg.Infrastructure.Tests/LibraryScanTests.cs')
s=p.read_text(encoding='utf-8')
s=re.sub(r'\.ScanAsync\(0,', '.ScanAsync(false,', s)
p.write_text(s,encoding='utf-8',newline='\n')
