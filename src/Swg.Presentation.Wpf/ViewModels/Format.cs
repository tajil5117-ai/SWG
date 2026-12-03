namespace Swg.Presentation.Wpf.ViewModels;

/// <summary>显示用的格式化：只在表现层做，业务层存原值。</summary>
public static class Format
{
    public static string Size(long? bytes) => bytes switch
    {
        null => "—",
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.0} KB",
        < 1024L * 1024 * 1024 => $"{bytes / (1024.0 * 1024):0.0} MB",
        _ => $"{bytes / (1024.0 * 1024 * 1024):0.00} GB",
    };

    public static string Time(DateTimeOffset? at) => at is null ? "—" : at.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    public static string Time(DateTimeOffset at) => at.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");

    public static string Verify(string state) => state switch
    {
        "verified" => "已校验",
        "failed" => "校验失败",
        "unverified" => "未校验",
        "superseded" => "已被新目录取代",
        _ => "未知",
    };
}
