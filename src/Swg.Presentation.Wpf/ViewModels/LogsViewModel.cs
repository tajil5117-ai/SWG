using System.Collections.ObjectModel;
using System.Windows.Input;
using Swg.Application.Abstractions;
using Swg.Presentation.Wpf.Infrastructure;

namespace Swg.Presentation.Wpf.ViewModels;

public sealed class LogsViewModel : ObservableObject, IPageLoadable
{
    private readonly ILibraryQuery _query;
    private string _category = "all";
    private IReadOnlyList<RecentOperation> _all = Array.Empty<RecentOperation>();

    public LogsViewModel(ILibraryQuery query)
    {
        _query = query;
        Rows = new ObservableCollection<OperationRowView>();
    }

    public ObservableCollection<OperationRowView> Rows { get; }

    public string Category
    {
        get => _category;
        set
        {
            if (SetProperty(ref _category, value))
            {
                Apply();
            }
        }
    }

    public string Summary { get; private set; } = "操作日志按时间倒序，最多显示 500 条。";

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        _all = await _query.ListRecentOperationsAsync(500, cancellationToken).ConfigureAwait(true);
        Apply();
        Summary = _all.Count == 0
            ? "还没有操作记录：保护、备份、恢复、扫描跑过之后会写在这里。"
            : $"共 {_all.Count} 条记录；当前筛选 {Rows.Count} 条。";
        OnPropertyChanged(nameof(Summary));
    }

    private void Apply()
    {
        Rows.Clear();
        var filtered = _category == "all" ? _all : _all.Where(r => r.Category == _category);
        foreach (var row in filtered)
        {
            Rows.Add(new OperationRowView(row));
        }
    }
}

public sealed class OperationRowView(RecentOperation row)
{
    public string At => Format.Time(row.At);

    public string Category => row.Category switch
    {
        "scan" => "扫描",
        "protect" => "保护",
        "backup" => "备份",
        "restore" => "恢复",
        "probe" => "平台检查",
        "db" => "数据库",
        _ => row.Category,
    };

    public string Action => row.Action;

    public string Target => row.Target ?? "—";

    public string Result => row.Result switch
    {
        "ok" or "succeeded" => "成功",
        "failed" => "失败",
        "warn" => "有警告",
        _ => row.Result,
    };

    public string ResultKind => row.Result is "failed" ? "danger" : row.Result is "warn" ? "warning" : "success";

    public string Risk => row.RiskLevel switch
    {
        "L0" => "只读",
        "L1" => "预授权",
        "L2" => "需确认",
        "L3" => "禁止",
        _ => row.RiskLevel,
    };
}
