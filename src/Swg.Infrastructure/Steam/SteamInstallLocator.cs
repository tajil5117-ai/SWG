namespace Swg.Infrastructure.Steam;

/// <summary>探测到的 Steam 安装。<see cref="RootPath"/> 是可用的安装根，<see cref="Source"/> 说明是怎么找到的。</summary>
public sealed record SteamInstallation(string RootPath, string Source);

/// <summary>
/// 定位 Steam 安装目录。不假设固定路径（见《06 技术架构》Steam 读取约束）：
/// 依次尝试显式指定 → 环境变量 → 常见安装位置；每个候选都必须真的有 steamapps 目录才算数。
/// 找不到时返回 null，由上层显示"未检测到 Steam"，不得猜。
/// </summary>
public static class SteamInstallLocator
{
    public const string RootOverrideVariable = "SWG_STEAM_ROOT";

    public static SteamInstallation? Locate(string? explicitRoot = null, IEnumerable<string>? extraCandidates = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitRoot) && IsValidRoot(explicitRoot))
        {
            return new SteamInstallation(Path.GetFullPath(explicitRoot.Trim()), "指定路径");
        }

        var fromEnvironment = Environment.GetEnvironmentVariable(RootOverrideVariable);
        if (!string.IsNullOrWhiteSpace(fromEnvironment) && IsValidRoot(fromEnvironment))
        {
            return new SteamInstallation(Path.GetFullPath(fromEnvironment.Trim()), $"环境变量 {RootOverrideVariable}");
        }

        if (extraCandidates is not null)
        {
            foreach (var candidate in extraCandidates)
            {
                if (IsValidRoot(candidate))
                {
                    return new SteamInstallation(Path.GetFullPath(candidate.Trim()), "用户配置");
                }
            }
        }

        foreach (var candidate in DefaultCandidates())
        {
            if (IsValidRoot(candidate))
            {
                return new SteamInstallation(Path.GetFullPath(candidate), "常见安装位置");
            }
        }

        return null;
    }

    /// <summary>steamapps 目录存在才算有效安装：只有个空目录不算。</summary>
    public static bool IsValidRoot(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            return Directory.Exists(Path.Combine(path.Trim(), "steamapps"));
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    public static IEnumerable<string> DefaultCandidates()
    {
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

        if (!string.IsNullOrWhiteSpace(programFilesX86))
        {
            yield return Path.Combine(programFilesX86, "Steam");
        }

        if (!string.IsNullOrWhiteSpace(programFiles))
        {
            yield return Path.Combine(programFiles, "Steam");
        }

        foreach (var drive in FixedDrives())
        {
            yield return Path.Combine(drive, "Steam");
            yield return Path.Combine(drive, "SteamLibrary");
            yield return Path.Combine(drive, "Program Files (x86)", "Steam");
        }
    }

    private static IEnumerable<string> FixedDrives()
    {
        DriveInfo[] drives;
        try
        {
            drives = DriveInfo.GetDrives();
        }
        catch (IOException)
        {
            yield break;
        }

        foreach (var drive in drives)
        {
            bool usable;
            try
            {
                usable = drive.DriveType == DriveType.Fixed && drive.IsReady;
            }
            catch (IOException)
            {
                usable = false;
            }

            if (usable)
            {
                yield return drive.RootDirectory.FullName;
            }
        }
    }
}
