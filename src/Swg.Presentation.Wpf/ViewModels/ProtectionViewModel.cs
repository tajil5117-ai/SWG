using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using Swg.Application.Abstractions;
using Swg.Presentation.Wpf.Infrastructure;

namespace Swg.Presentation.Wpf.ViewModels;

public sealed class ProtectionViewModel : ObservableObject, IPageLoadable
{
    private readonly ILibraryQuery _query;
    private bool _loaded;
    private string _status = "正在读取保护记录…";

    public ProtectionViewModel(ILibraryQuery query)
    {
        _query = query;
        Links = new ObservableCollection<ProtectionRowView>();
        Backups = new ObservableCollection<BackupRowView>();
        LoadCommand = new RelayCommand(_ => _ = LoadAsync());
    }

    public ObservableCollection<ProtectionRowView> Links { get; }

    public ObservableCollection<BackupRowView> Backups { get; }

    public ICommand LoadCommand { get; }

    public string Status { get => _status; private set => SetProperty(ref _status, value); }

    public int LinkedCount => Links.Count;

    public int LinkedFileCount => Links.Sum(r => r.FileCount);

    public int BackupCount => Backups.Count;

    public int FailedCount => Links.Count(r => r.IsFailed) + Backups.Count(r => r.IsFailed);

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var links = await _query.ListProtectionAsync(2000, cancellationToken).ConfigureAwait(true);
            var backups = await _query.ListBackupsAsync(2000, cancellationToken).ConfigureAwait(true);

            Links.Clear();
            foreach (var row in links.Where(r => r.Kind == "hard_link"))
            {
                Links.Add(new ProtectionRowView(row));
            }

            Backups.Clear();
            foreach (var row in backups)
            {
                Backups.Add(new BackupRowView(row));
            }

            _loaded = true;
            Status = Links.Count == 0 && Backups.Count == 0
                ? "还没有任何保护记录。订阅确认后会在扫描时自动建立硬链接保护。"
                : $"硬链接保护 {Links.Count} 个模组 / {LinkedFileCount} 个文件；独立备份 {Backups.Count} 份。";
            OnPropertyChanged(nameof(LinkedCount));
            OnPropertyChanged(nameof(LinkedFileCount));
            OnPropertyChanged(nameof(BackupCount));
            OnPropertyChanged(nameof(FailedCount));
        }
        catch (Exception ex)
        {
            Status = $"读取保护记录失败：{ex.Message}";
        }

        _ = _loaded;
    }
}

public sealed class ProtectionRowView(ProtectionRow row)
{
    public string Name => row.ModName;

    public string Kind => row.Kind == "hard_link" ? "硬链接保护" : "独立备份";

    /// <summary>只显示 appid/workshop_id，完整路径在详情里给，避免表格里一长串盘符。</summary>
    public string RelativePath => row.RelativePath ?? "—";

    public string Verify => Format.Verify(row.VerifyState);

    public string VerifyKind => row.VerifyState == "failed" ? "danger" : row.VerifyState == "verified" ? "success" : "neutral";

    public string Files => row.FileCount is null ? "—" : $"{row.FileCount} 个文件";

    public string VerifiedAt => Format.Time(row.VerifiedAt);

    public string CreatedAt => Format.Time(row.CreatedAt);

    public bool IsFailed => row.VerifyState == "failed";

    public int FileCount => row.FileCount ?? 0;
}

public sealed class BackupRowView(BackupRow row)
{
    public long ModId => row.ModId;

    public long? AppId => row.AppId;

    public string? WorkshopId => row.WorkshopId;

    public string Name => row.ModName;

    public string CreatedAt => Format.Time(row.CreatedAt);

    public string Size => Format.Size(row.SizeBytes);

    public string Files => row.FileCount is null ? "—" : $"{row.FileCount} 个";

    public string Verify => Format.Verify(row.VerifyState);

    public string VerifyKind => row.VerifyState == "failed" ? "danger" : row.VerifyState == "verified" ? "success" : "neutral";

    public string Source => "下架自动";

    public string ShortRoot
    {
        get
        {
            var root = row.Root;
            if (string.IsNullOrEmpty(root))
            {
                return "—";
            }

            var parts = root.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
            return parts.Length <= 3 ? root : "...\\" + string.Join("\\", parts.Skip(parts.Length - 3));
        }
    }

    public string Root => row.Root;

    public bool IsFailed => row.VerifyState == "failed";
}
