import pathlib

# --- 1) 修 getter：key 不存在 = 允许 ---
p = pathlib.Path('src/Swg.Presentation.Wpf/ViewModels/GamesViewModel.cs')
s = p.read_text(encoding='utf-8')
s = s.replace('''        _getPolicy = appId => _policy is null ? true : !_policySet.ContainsKey(appId.ToString(System.Globalization.CultureInfo.InvariantCulture))
            ? true
            : _policySet[appId.ToString(System.Globalization.CultureInfo.InvariantCulture)];''','''        _getPolicy = appId =>
            !_policySet.TryGetValue(appId.ToString(System.Globalization.CultureInfo.InvariantCulture), out var enabled) || enabled;''')

# 加载游戏时顺带把策略读进来
if 'await LoadPolicyAsync()' not in s:
    s = s.replace('''    public async Task EnsureLoadedAsync''','''    public async Task EnsureLoadedAsync''')
    # 在 _rows 填充之后插入
    s = s.replace('''        ApplySort();''','''        await LoadPolicyAsync().ConfigureAwait(true);
        ApplySort();''', 1)
p.write_text(s, encoding='utf-8', newline='\n')

# --- 2) 游戏页加一列开关 ---
p = pathlib.Path('src/Swg.Presentation.Wpf/Views/Pages/GamesPage.xaml')
s = p.read_text(encoding='utf-8')
if 'AutoProtect' not in s:
    s = s.replace('''                    <Button''', '''                    <CheckBox Content="自动保护" IsChecked="{Binding AutoProtect, Mode=TwoWay}"
                              VerticalAlignment="Center" Margin="0,0,12,0"
                              ToolTip="取消勾选：这个游戏下的模组扫描时不再自动建硬链接" />
                    <Button''', 1)
p.write_text(s, encoding='utf-8', newline='\n')

# --- 3) 扫描中心显示预估 ---
p = pathlib.Path('src/Swg.Presentation.Wpf/ViewModels/ScansViewModel.cs')
s = p.read_text(encoding='utf-8')
if 'EstimateText' not in s:
    s = s.replace('''    public bool IsBusy''','''    /// <summary>按上次实测速度给的预估；没有历史数据就明说"还没测过"，不编数字。</summary>
    private string _estimateText = "自动保护耗时：还没有实测数据，第一次跑完会给预估。";

    public string EstimateText
    {
        get => _estimateText;
        private set => SetProperty(ref _estimateText, value);
    }

    public bool IsBusy''', 1)
p.write_text(s, encoding='utf-8', newline='\n')

p = pathlib.Path('src/Swg.Presentation.Wpf/Views/Pages/ScansPage.xaml')
s = p.read_text(encoding='utf-8')
if 'EstimateText' not in s:
    s = s.replace('''        <Border Grid.Row="2"''','''        <TextBlock Grid.Row="1" Style="{StaticResource Text.Caption}" Margin="0,44,0,0"
                   Foreground="{DynamicResource Brush.Text.Tertiary}" Text="{Binding EstimateText}" />

        <Border Grid.Row="2"''', 1)
p.write_text(s, encoding='utf-8', newline='\n')
print('ok')
