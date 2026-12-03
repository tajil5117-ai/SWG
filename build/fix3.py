import pathlib,re
files={
 'src/Swg.Presentation.Wpf/ViewModels/OverviewViewModel.cs': '.ScanAsync(20)',
 'src/Swg.Presentation.Wpf/ViewModels/ScansViewModel.cs': '.ScanAsync(AutoProtect ? AutoProtectLimit : 0, CancellationToken.None)',
}
for f,old in files.items():
    p=pathlib.Path(f); s=p.read_text(encoding='utf-8')
    new='.ScanAsync(true)' if 'Overview' in f else '.ScanAsync(AutoProtect, CancellationToken.None)'
    s=s.replace(old,new); p.write_text(s,encoding='utf-8',newline='\n')
p=pathlib.Path('tests/Swg.Infrastructure.Tests/LibraryScanTests.cs')
s=p.read_text(encoding='utf-8'); s=s.replace('.ScanAsync(0, token)','.ScanAsync(false, token)'); p.write_text(s,encoding='utf-8',newline='\n')
p=pathlib.Path('src/Swg.App/Diagnostics/LibraryScanRunner.cs')
s=p.read_text(encoding='utf-8'); s=s.replace('.ScanAsync(0, ','.ScanAsync(false, '); p.write_text(s,encoding='utf-8',newline='\n')
# 自动保护开关不再控制"上限"，只是暂停
p=pathlib.Path('src/Swg.Presentation.Wpf/Views/Pages/ScansPage.xaml')
s=p.read_text(encoding='utf-8')
s=s.replace('扫描时自动建立硬链接保护（本次最多 20 个）','扫描时自动建立硬链接保护（可在游戏/模组里单独关掉）')
p.write_text(s,encoding='utf-8',newline='\n')
