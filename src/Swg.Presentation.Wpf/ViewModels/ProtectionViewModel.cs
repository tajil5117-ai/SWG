using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using Swg.Application.Abstractions;
using Swg.Application.Backup;
using Swg.Presentation.Wpf.Infrastructure;

namespace Swg.Presentation.Wpf.ViewModels;

public sealed class ProtectionViewModel : ObservableObject, IPageLoadable
{
    private readonly ILibraryQuery _query;
    private readonly IndependentBackupService? _backup;
    private bool _loaded;
    private string _status = "正在读取保护记录…";
    private string _filesTitle = "选一份独立备份，看它到底存了哪些文件。";
    private BackupRowView? _selectedBackup;

    public ProtectionViewModel(ILibraryQuery query, IndependentBackupService? backup = null)
    {
        _query = query;
        _backup = backup;
        Links = new ObservableCollection<ProtectionRowView>();
        Backups = new ObservableCollection<BackupRowView>();
        Files = new ObservableCollection<BackupFileView>();
        LoadCommand = new RelayCommand(_ => _ = LoadAsync());
        ReVerifyCommand = new RelayCommand(row => _ = ReVerifyAsync(row as BackupRowView), row => row is BackupRowView && _backup is not null);
        ShowFilesCommand = new RelayCommand(row => _ = ShowFilesAsync(row as BackupRowView));
    }

    public ObservableCollection<BackupFileView> Files { get; }

    public ICommand ReVerifyCommand { get; }

    public ICommand ShowFilesCommand { get; }

    public string FilesTitle { get => _filesTitle; private set => SetProperty(ref _filesTitle, value); }

    public BackupRowView? SelectedBackup { get => _selectedBackup; set => SetProperty(ref _selectedBackup, value); }

    /// <summary>重新校验一份备份：逐文件比对 manifest，结果直接落库并刷新本页。</summary>
    public async Task ReVerifyAsync(BackupRowView? row)
    {
        if (row is null || _backup is null)
        {
            return;
        }

        Status = $"正在校验「{row.Name}」…";
        try
        {
            var result = row.Manifest is null
                ? "failed"
                : _backup.Verify(row.Id, row.ModId, row.Root, row.Manifest);
            Status = result == "verified"
                ? $"「{row.Name}」校验通过：对得上 manifest.json。"
                : $"「{row.Name}」校验没通过：文件缺失、内容变了或读不出来，详情见备份记录。";
            await LoadAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            Status = $"校验失败：{ex.Message}";
        }
    }

    public async Task ShowFilesAsync(BackupRowView? row)
    {
        if (row is null)
        {
            return;
        }

        SelectedBackup = row;
        Files.Clear();
        try
        {
            foreach (var file in await _query.ListBackupFilesAsync(row.Root).ConfigureAwait(true))
            {
                Files.Add(new BackupFileView(file));
            }

            OnPropertyChanged(nameof(HasFiles));
            FilesTitle = Files.Count == 0
                ? $"「{row.Name}」的 manifest.json 读不到，无法列出文件。"
                : $"「{row.Name}」的文件（{Files.Count} 个，来自 manifest.json）";
        }
        catch (Exception ex)
        {
            FilesTitle = $"列出文件失败：{ex.Message}";
        }
    }

    public ObservableCollection<ProtectionRowView> Links { get; }

    public ObservableCollection<BackupRowView> Backups { get; }

    public ICommand LoadCommand { get; }

    public string Status { get => _status; private set => SetProperty(ref _status, value); }

    public bool HasLinks => Links.Count > 0;

    public bool HasBackups => Backups.Count > 0;

    public bool HasFiles => Files.Count > 0;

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
            OnPropertyChanged(nameof(HasLinks));
            OnPropertyChanged(nameof(HasBackups));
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
    public long Id => row.Id;

    public string? Manifest => row.ManifestSha256;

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

/// <summary>一份备份里的一行文件。</summary>
public sealed class BackupFileView(BackupFileRow row)
{
    public string RelativePath => row.RelativePath;

    public string ShortHash => row.Sha256.Length <= 16 ? row.Sha256 : row.Sha256[..16] + "…";

    public string Sha256 => row.Sha256;
}
