namespace Swg.App.Startup;

/// <summary>
/// 启动参数
/// --safe-mode 只读模式：不自动执行任何会写文件或数据库的自动动作；
/// --self-check &lt;目录&gt; 渲染自检，结果码 0；
/// --steam-probe &lt;appid&gt; 只读探测本机 Steam 库，结果码 0，不建窗口；
/// --library-scan 扫描资料库写入档案，结果码 0，不建窗口。
/// </summary>
public sealed record StartupOptions(
    bool SafeMode,
    string? SelfCheckDirectory,
    long? SteamProbeAppId,
    bool LibraryScan)
{
    public static StartupOptions Parse(IReadOnlyList<string> args)
    {
        var safeMode = false;
        string? selfCheck = null;
        long? steamProbe = null;
        var libraryScan = false;

        for (var i = 0; i < args.Count; i++)
        {
            switch (args[i])
            {
                case "--safe-mode":
                    safeMode = true;
                    break;
                case "--self-check" when i + 1 < args.Count:
                    selfCheck = args[++i];
                    break;
                case "--steam-probe" when i + 1 < args.Count && long.TryParse(args[i + 1], out var appId):
                    steamProbe = appId;
                    i++;
                    break;
                case "--library-scan":
                    libraryScan = true;
                    break;
            }
        }

        return new StartupOptions(safeMode, selfCheck, steamProbe, libraryScan);
    }
}
