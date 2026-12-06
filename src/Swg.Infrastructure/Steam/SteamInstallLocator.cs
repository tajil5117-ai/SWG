using Microsoft.Win32;

namespace Swg.Infrastructure.Steam;

/// <summary>探测到的 Steam 安装。<see cref="RootPath"/> 是可用的安装根，<see cref="Source"/> 说明是怎么找到的。</summary>
public sealed record SteamInstallation(string RootPath, string Source);

/// <summary>
/// 定位 Steam 安装目录。不假设固定路径（见《06 技术架构》Steam 读取约束）：
/// 依次尝试显式指定 → 环境变量 → 用户配置 → 注册表（Steam 自己记的安装位置）→ 常见安装位置；
/// 每个候选都必须真的有 steamapps 目录才算数。
/// 找不到时返回 null，由上层显示"未检测到 Steam"，不得猜。
/// </summary>
public static class SteamInstallLocator
{
    public const string RootOverrideVariable = "SWG_STEAM_ROOT";

    public static SteamInstallation? Locate(
        string? explicitRoot = null,
        IEnumerable<string>? extraCandidates = null,
        IEnumerable<string>? registryCandidates = null)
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

        // Steam 可以装在任意目录，注册表里记着用户真正选的位置；先信它，再退回按盘符猜。
#pragma warning disable CA1416 // 产品只在 Windows 上跑；这里的注册表读取是 Windows 专有 API
        foreach (var candidate in registryCandidates ?? RegistryCandidates())
#pragma warning restore CA1416
        {
            if (IsValidRoot(candidate))
            {
                return new SteamInstallation(Path.GetFullPath(candidate.Trim()), "注册表 SteamPath");
            }
        }

        // 按盘符猜的时候，带 steam.exe 的才算“安装目录”；只有 steamapps 的多半是库目录
        // （例如 D:\steamapps），拿它当根会读不到 libraryfolders.vdf，只剩这一个库。
        var guessed = DefaultCandidates().Where(IsValidRoot).ToList();

        foreach (var candidate in guessed.Where(HasSteamExe))
        {
            return new SteamInstallation(Path.GetFullPath(candidate), "常见安装位置");
        }

        foreach (var candidate in guessed)
        {
            return new SteamInstallation(Path.GetFullPath(candidate), "常见安装位置（只有 steamapps）");
        }

        return null;
    }

    /// <summary>
    /// 从注册表读 Steam 自己记录的安装位置。HKCU\Software\Valve\Steam 的 SteamPath 是用户级设置
    /// （自定义安装目录时只有它准确），HKLM 的 InstallPath 作为兜底。
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static IEnumerable<string> RegistryCandidates()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (hive, subKey, valueName) in new[]
        {
            (RegistryHive.CurrentUser, @"Software\Valve\Steam", "SteamPath"),
            (RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
            (RegistryHive.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath"),
        })
        {
            string? path = null;
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
                using var key = baseKey.OpenSubKey(subKey);
                path = key?.GetValue(valueName) as string;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
            {
                path = null;
            }

            if (string.IsNullOrWhiteSpace(path))
            {
                continue;
            }

            // 注册表里常见 "c:/program files (x86)/steam" 这种正斜杠写法，Path 能正确归一化。
            var normalized = path.Trim().Replace('/', '\\');
            if (normalized.Length > 1 && normalized[1] == ':' && char.IsLower(normalized[0]))
            {
                normalized = char.ToUpperInvariant(normalized[0]) + normalized[1..];
            }
            if (seen.Add(normalized))
            {
                yield return normalized;
            }
        }
    }

    /// <summary>安装目录里应该有 steam.exe；只有 steamapps 的是库目录。</summary>
    public static bool HasSteamExe(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            return File.Exists(Path.Combine(path.Trim(), "steam.exe"));
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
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
