import pathlib
p=pathlib.Path('src/Swg.App/App.xaml.cs')
s=p.read_text(encoding='utf-8')
if 'ProtectionPolicyStore' not in s:
    s=s.replace('collection.AddSingleton<IShellLauncher, ShellLauncher>();',
'''collection.AddSingleton<IShellLauncher, ShellLauncher>();
        collection.AddSingleton<ProtectionPolicyStore>();
        collection.AddSingleton<IProtectionPolicy>(sp => sp.GetRequiredService<ProtectionPolicyStore>());
        collection.AddSingleton<IProtectionTimingStore>(sp => sp.GetRequiredService<ProtectionPolicyStore>());''')
    s=s.replace('using Swg.Infrastructure.Windows;','using Swg.Infrastructure.Windows;\nusing Swg.Infrastructure.Data.Repositories;')
p.write_text(s,encoding='utf-8',newline='\n')
