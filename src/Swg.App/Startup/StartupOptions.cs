namespace Swg.App.Startup;

/// <summary>
/// 启动参数
/// --safe-mode 只读模式：不自动执行任何会写文件或数据库的自动动作；
/// --self-check &lt;目录&gt; 渲染自检，结果码 0；
/// --steam-probe &lt;appid&gt; 只读探测本机 Steam 库，结果码 0，不建窗口；
/// --library-scan 扫描资料库写入档案，结果码 0，不建窗口；
/// --protect &lt;n&gt; 为最小的 n 个模组建立硬链接保护，结果码 0，不建窗口；
/// --db-backup 给当前数据库留一份快照；--db-restore &lt;文件&gt; 用快照覆盖当前库（会先备份现有库）。
/// </summary>
public sealed record StartupOptions(
    bool SafeMode,
    string? SelfCheckDirectory,
    long? SteamProbeAppId,
    bool LibraryScan,
    bool FullScan,
    int ProtectCount,
    long? ProtectModId = null,
    long? BackupModId = null,
    bool BackupVerify = false,
    bool DbCheck = false, bool DbBackup = false,
    int PlatformCheckCount = 0,
    long? RestorePlanModId = null,
    long? RestorePlanId = null,
    int CatalogSyncCount = 0,
    string? DbRestorePath = null,
    bool Diagnose = false)
{
    public static StartupOptions Parse(IReadOnlyList<string> args)
    {
        var safeMode = false;
        string? selfCheck = null;
        long? steamProbe = null;
        var libraryScan = false;
        var fullScan = false;
        var protectCount = 0;
        long? protectModId = null;
        long? backupModId = null;
        var backupVerify = false;
        var dbCheck = false;
        var dbBackup = false;
        var platformCheck = 0;
        long? restorePlan = null;
        long? restoreRun = null;
        var catalogSync = 0;
        string? dbRestore = null;
        var diagnose = false;

        for (var i = 0; i < args.Count; i++)
        {
            switch (args[i])
            {
                case "--db-restore" when i + 1 < args.Count:
                    dbRestore = args[++i];
                    break;
                case "--diagnose":
                    diagnose = true;
                    break;
                case "--db-check":
                    dbCheck = true;
                    break;
                case "--db-backup":
                    dbBackup = true;
                    break;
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
                case "--full-scan":
                    fullScan = true;
                    break;
                case "--library-scan":
                    libraryScan = true;
                    break;
                case "--protect" when i + 1 < args.Count && int.TryParse(args[i + 1], out var protect):
                    protectCount = protect;
                    i++;
                    break;
                case "--restore-plan" when i + 1 < args.Count && long.TryParse(args[i + 1], out var restorePlanId):
                    restorePlan = restorePlanId;
                    i++;
                    break;
                case "--restore" when i + 1 < args.Count && long.TryParse(args[i + 1], out var restoreRunId):
                    restoreRun = restoreRunId;
                    i++;
                    break;
                case "--platform-check" when i + 1 < args.Count && int.TryParse(args[i + 1], out var platformCount):
                    platformCheck = platformCount;
                    i++;
                    break;
                case "--catalog-sync" when i + 1 < args.Count && int.TryParse(args[i + 1], out var catalogCount):
                    catalogSync = catalogCount;
                    i++;
                    break;
                case "--backup" when i + 1 < args.Count && long.TryParse(args[i + 1], out var backupMod):
                    backupModId = backupMod;
                    i++;
                    break;
                case "--backup-verify" when i + 1 < args.Count && long.TryParse(args[i + 1], out var verifyMod):
                    backupModId = verifyMod;
                    backupVerify = true;
                    i++;
                    break;
                case "--protect-mod" when i + 1 < args.Count && long.TryParse(args[i + 1], out var protectMod):
                    protectModId = protectMod;
                    i++;
                    break;
            }
        }

        return new StartupOptions(safeMode, selfCheck, steamProbe, libraryScan, fullScan, protectCount, protectModId, backupModId, backupVerify, dbCheck, dbBackup, platformCheck, restorePlan, restoreRun, catalogSync, dbRestore, diagnose);
    }
}
