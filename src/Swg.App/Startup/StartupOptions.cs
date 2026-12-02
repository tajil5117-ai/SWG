namespace Swg.App.Startup;

/// <summary>
/// 启动参数：
/// --safe-mode 只读模式，不触发任何会改文件或数据库的自动动作；
/// --self-check &lt;目录&gt; 渲染自检，正常退出码 0；
/// --steam-probe &lt;appid&gt; 只读探测本机 Steam 库，输出结果后退出，不建窗口。
/// </summary>
public sealed record StartupOptions(bool SafeMode, string? SelfCheckDirectory, long? SteamProbeAppId)
{
    public static StartupOptions Parse(IReadOnlyList<string> args)
    {
        var safeMode = false;
        string? selfCheck = null;
        long? steamProbe = null;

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
            }
        }

        return new StartupOptions(safeMode, selfCheck, steamProbe);
    }
}
