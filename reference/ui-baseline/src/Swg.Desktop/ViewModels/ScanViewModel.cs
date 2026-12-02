using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Threading;
using Swg.Desktop.Infrastructure;
using Swg.Desktop.Models;
using Swg.Desktop.Services;

namespace Swg.Desktop.ViewModels;

public sealed class ScanStage : ObservableObject
{
    private string _state = "pending";
    private string _detail = "";

    public string Index { get; init; } = "";
    public string Title { get; init; } = "";
    public double From { get; init; }
    public double To { get; init; }

    public string State
    {
        get => _state;
        set => SetProperty(ref _state, value);
    }

    public string Detail
    {
        get => _detail;
        set => SetProperty(ref _detail, value);
    }
}

public sealed class ScanViewModel : ObservableObject
{
    private readonly DispatcherTimer _timer;
    private readonly Random _rnd = new(7);
    private double _progress;
    private bool _isRunning;
    private bool _isPaused;
    private string _currentFile = "等待开始";
    private string _banner = "";
    private string _bannerKey = "info";
    private bool _bannerVisible;

    public ScanViewModel()
    {
        Issues = new ObservableCollection<ScanIssue>();
        Stages = new ObservableCollection<ScanStage>
        {
            new() { Index = "01", Title = "读取资料库索引", From = 0, To = 15, Detail = "解析 4 个 vault 配置文件" },
            new() { Index = "02", Title = "计算文件哈希", From = 15, To = 70, Detail = "SHA-256，按 4 MB 分块读取" },
            new() { Index = "03", Title = "比对基线", From = 70, To = 92, Detail = "与 v2026.12.02-01 快照逐文件比对" },
            new() { Index = "04", Title = "汇总异常", From = 92, To = 100, Detail = "分级、去重、生成报告" }
        };

        StartCommand = new RelayCommand(Start, () => !IsRunning);
        PauseCommand = new RelayCommand(Pause, () => IsRunning);
        ResetCommand = new RelayCommand(Reset);

        _timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(70)
        };
        _timer.Tick += OnTick;
    }

    public ObservableCollection<ScanIssue> Issues { get; }
    public ObservableCollection<ScanStage> Stages { get; }

    public ICommand StartCommand { get; }
    public ICommand PauseCommand { get; }
    public ICommand ResetCommand { get; }

    public bool HasIssues => Issues.Count > 0;

    public double Progress
    {
        get => _progress;
        private set
        {
            if (!SetProperty(ref _progress, value)) return;
            OnPropertyChanged(nameof(ProgressText));
            OnPropertyChanged(nameof(ScannedText));
            OnPropertyChanged(nameof(ElapsedText));
            UpdateStages();
        }
    }

    public string ProgressText => $"{Progress:0}%";
    public string ScannedText => $"{(int)(Progress / 100 * 18431):N0} / 18,431 文件";
    public string ElapsedText
    {
        get
        {
            var seconds = (int)(Progress / 100 * 161);
            return $"{seconds / 60} 分 {seconds % 60} 秒";
        }
    }

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (!SetProperty(ref _isRunning, value)) return;
            OnPropertyChanged(nameof(StatusText));
            (StartCommand as RelayCommand)?.RaiseCanExecuteChanged();
            (PauseCommand as RelayCommand)?.RaiseCanExecuteChanged();
        }
    }

    public bool IsPaused
    {
        get => _isPaused;
        private set
        {
            if (!SetProperty(ref _isPaused, value)) return;
            OnPropertyChanged(nameof(StatusText));
        }
    }

    public string StatusText => IsRunning ? (IsPaused ? "已暂停" : "扫描中") : (Progress >= 100 ? "已完成" : "空闲");

    public string CurrentFile
    {
        get => _currentFile;
        private set => SetProperty(ref _currentFile, value);
    }

    public string Banner
    {
        get => _banner;
        private set => SetProperty(ref _banner, value);
    }

    public string BannerKey
    {
        get => _bannerKey;
        private set => SetProperty(ref _bannerKey, value);
    }

    public bool BannerVisible
    {
        get => _bannerVisible;
        private set => SetProperty(ref _bannerVisible, value);
    }

    public int IssueCount => Issues.Count;
    public int CriticalCount => Issues.Count(i => i.Severity == IssueSeverity.Critical);

    private void Start()
    {
        if (Progress >= 100) Reset();

        IsPaused = false;
        IsRunning = true;
        BannerVisible = false;
        _timer.Start();
    }

    private void Pause()
    {
        IsPaused = !IsPaused;
        if (IsPaused) _timer.Stop();
        else _timer.Start();
    }

    private void Reset()
    {
        _timer.Stop();
        IsRunning = false;
        IsPaused = false;
        Progress = 0;
        Issues.Clear();
        OnPropertyChanged(nameof(HasIssues));
        OnPropertyChanged(nameof(IssueCount));
        OnPropertyChanged(nameof(CriticalCount));
        CurrentFile = "等待开始";
        BannerVisible = false;

        foreach (var stage in Stages)
        {
            stage.State = "pending";
            stage.Detail = stage.Index switch
            {
                "01" => "解析 4 个 vault 配置文件",
                "02" => "SHA-256，按 4 MB 分块读取",
                "03" => "与 v2026.12.02-01 快照逐文件比对",
                _ => "分级、去重、生成报告"
            };
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        var step = 0.35 + _rnd.NextDouble() * 1.6;
        var next = Math.Min(100, Progress + step);
        Progress = next;

        var pool = Issues.Count;
        CurrentFile = pool switch
        {
            _ when next < 15 => "读取 steamapps/workshop/appworkshop_*.acf",
            _ when next < 70 => "计算 " + PickFile(),
            _ when next < 92 => "比对 " + PickFile(),
            _ => "汇总异常并写入报告"
        };

        if (next >= 45 && Issues.Count == 0) AddIssue(MockData.BuildIssues()[0]);
        if (next >= 62 && Issues.Count < 3) AddIssue(MockData.BuildIssues()[1]);
        if (next >= 78 && Issues.Count < 5) AddIssue(MockData.BuildIssues()[2]);
        if (next >= 90 && Issues.Count < 8)
        {
            foreach (var issue in MockData.BuildIssues().Skip(Issues.Count))
                AddIssue(issue);
        }

        if (next >= 100)
        {
            _timer.Stop();
            IsRunning = false;
            CurrentFile = "扫描完成";
            Banner = $"扫描完成：检查 18,431 个文件，发现 {IssueCount} 项异常，其中 {CriticalCount} 项需立即处理。";
            BannerKey = "warning";
            BannerVisible = true;
        }
    }

    private void AddIssue(ScanIssue issue)
    {
        Issues.Add(issue);
        OnPropertyChanged(nameof(HasIssues));
        OnPropertyChanged(nameof(IssueCount));
        OnPropertyChanged(nameof(CriticalCount));
    }

    private string PickFile()
    {
        var names = new[]
        {
            "content/3128874611/Data/meshes.pak",
            "content/3140217788/Textures/terrain_04.dds",
            "content/3100998421/Scripts/main.lua",
            "content/3155560213/Audio/ambience.bank",
            "content/3098877433/Data/ui_atlas.pak"
        };
        return names[_rnd.Next(names.Length)];
    }

    private void UpdateStages()
    {
        foreach (var stage in Stages)
        {
            if (Progress >= stage.To)
            {
                stage.State = "done";
                stage.Detail = "已完成";
            }
            else if (Progress >= stage.From)
            {
                stage.State = "active";
            }
            else
            {
                stage.State = "pending";
            }
        }
    }
}
