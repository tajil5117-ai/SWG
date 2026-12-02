namespace Swg.App.Startup;

/// <summary>
/// 启动参数。--safe-mode：跳过主题应用与任何后续自动任务，用于排障；
/// --self-check &lt;目录&gt;：渲染自检后退出，返回码非 0 表示骨架不完整。
/// </summary>
public sealed record StartupOptions(bool SafeMode, string? SelfCheckDirectory)
{
    public static StartupOptions Parse(IReadOnlyList<string> args)
    {
        var safeMode = false;
        string? selfCheck = null;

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
            }
        }

        return new StartupOptions(safeMode, selfCheck);
    }
}
