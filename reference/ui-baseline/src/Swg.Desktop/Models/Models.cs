namespace Swg.Desktop.Models;

public enum ModState
{
    Protected,   // 已保护
    Pending,     // 待验证
    Modified,    // 被改动
    Missing,     // 缺失
    Conflict     // 冲突
}

public sealed class ModCopy
{
    public string Library { get; init; } = "";
    public string Path { get; init; } = "";
    public string Size { get; init; } = "";
    public string Hash { get; init; } = "";
    public string State { get; init; } = "";
    public bool IsPrimary { get; init; }
}

public sealed class ModEntry
{
    public string Name { get; init; } = "";
    public string WorkshopId { get; init; } = "";
    public string Author { get; init; } = "";
    public string Game { get; init; } = "";
    public string Size { get; init; } = "";
    public string Updated { get; init; } = "";
    public ModState State { get; init; }
    public int CopyCount { get; init; }
    public int IssueCount { get; init; }
    public bool IsTracked { get; init; }
    public IReadOnlyList<ModCopy> Copies { get; init; } = Array.Empty<ModCopy>();

    public string StateText => State switch
    {
        ModState.Protected => "已保护",
        ModState.Pending => "待验证",
        ModState.Modified => "被改动",
        ModState.Missing => "缺失",
        ModState.Conflict => "冲突",
        _ => "未知"
    };

    public string StateKey => State switch
    {
        ModState.Protected => "success",
        ModState.Pending => "info",
        ModState.Modified => "warning",
        ModState.Missing => "danger",
        ModState.Conflict => "danger",
        _ => "neutral"
    };

    public string CopyText => CopyCount > 1 ? $"{CopyCount} 份副本" : "单份";
    public bool HasCopies => CopyCount > 1;
}

public enum IssueSeverity { Low, Medium, High, Critical }

public sealed class ScanIssue
{
    public IssueSeverity Severity { get; init; }
    public string Title { get; init; } = "";
    public string Detail { get; init; } = "";
    public string Target { get; init; } = "";
    public string Time { get; init; } = "";

    public string SeverityText => Severity switch
    {
        IssueSeverity.Critical => "严重",
        IssueSeverity.High => "高",
        IssueSeverity.Medium => "中",
        _ => "低"
    };

    public string SeverityKey => Severity switch
    {
        IssueSeverity.Critical => "danger",
        IssueSeverity.High => "danger",
        IssueSeverity.Medium => "warning",
        _ => "neutral"
    };
}

public enum ActivityKind { Scan, Protect, Restore, Modify }

public sealed class ActivityItem
{
    public ActivityKind Kind { get; init; }
    public string Title { get; init; } = "";
    public string Detail { get; init; } = "";
    public string Time { get; init; } = "";
    public string KindKey => Kind switch
    {
        ActivityKind.Protect => "success",
        ActivityKind.Restore => "info",
        ActivityKind.Modify => "warning",
        _ => "accent"
    };
}
