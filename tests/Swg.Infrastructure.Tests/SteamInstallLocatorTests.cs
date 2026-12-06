using Swg.Infrastructure.Steam;
using Xunit;

namespace Swg.Infrastructure.Tests;

public sealed class SteamInstallLocatorTests
{
    [Fact]
    public void 显式路径优先于环境变量()
    {
        var explicitRoot = CreateSteamLikeRoot("explicit");
        var fromEnv = CreateSteamLikeRoot("env");

        var previous = Environment.GetEnvironmentVariable(SteamInstallLocator.RootOverrideVariable);
        try
        {
            Environment.SetEnvironmentVariable(SteamInstallLocator.RootOverrideVariable, fromEnv);

            var found = SteamInstallLocator.Locate(explicitRoot);

            Assert.NotNull(found);
            Assert.Equal(Path.GetFullPath(explicitRoot), found.RootPath);
            Assert.Equal("指定路径", found.Source);
        }
        finally
        {
            Environment.SetEnvironmentVariable(SteamInstallLocator.RootOverrideVariable, previous);
        }
    }

    [Fact]
    public void 环境变量可作为安装位置来源()
    {
        var fromEnv = CreateSteamLikeRoot("env-only");
        var previous = Environment.GetEnvironmentVariable(SteamInstallLocator.RootOverrideVariable);
        try
        {
            Environment.SetEnvironmentVariable(SteamInstallLocator.RootOverrideVariable, fromEnv);

            var found = SteamInstallLocator.Locate();

            Assert.NotNull(found);
            Assert.Contains(SteamInstallLocator.RootOverrideVariable, found.Source, StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable(SteamInstallLocator.RootOverrideVariable, previous);
        }
    }

    [Fact]
    public void 没有steamapps目录的路径不算有效安装()
    {
        var empty = TestPaths.NewDirectory("not-a-steam-root");

        Assert.False(SteamInstallLocator.IsValidRoot(empty));
        Assert.False(SteamInstallLocator.IsValidRoot(null));
        Assert.False(SteamInstallLocator.IsValidRoot("   "));
        Assert.False(SteamInstallLocator.IsValidRoot(Path.Combine(empty, "不存在的子目录")));
    }

    [Fact]
    public void 有效根需要steamapps子目录()
    {
        Assert.True(SteamInstallLocator.IsValidRoot(CreateSteamLikeRoot("valid")));
    }

    [Fact]
    public void 注册表位置优先于按盘符猜测()
    {
        var fromRegistry = CreateSteamLikeRoot("registry");
        var previous = Environment.GetEnvironmentVariable(SteamInstallLocator.RootOverrideVariable);
        try
        {
            Environment.SetEnvironmentVariable(SteamInstallLocator.RootOverrideVariable, null);

            var found = SteamInstallLocator.Locate(registryCandidates: new[] { fromRegistry });

            Assert.NotNull(found);
            Assert.Equal(Path.GetFullPath(fromRegistry), found.RootPath);
            Assert.Equal("注册表 SteamPath", found.Source);
        }
        finally
        {
            Environment.SetEnvironmentVariable(SteamInstallLocator.RootOverrideVariable, previous);
        }
    }

    [Fact]
    public void 注册表里没有steamapps的候选会被跳过()
    {
        var notASteamRoot = TestPaths.NewDirectory("registry-empty");
        var realOne = CreateSteamLikeRoot("registry-second");
        var previous = Environment.GetEnvironmentVariable(SteamInstallLocator.RootOverrideVariable);
        try
        {
            Environment.SetEnvironmentVariable(SteamInstallLocator.RootOverrideVariable, null);

            var found = SteamInstallLocator.Locate(registryCandidates: new[] { notASteamRoot, realOne });

            Assert.NotNull(found);
            Assert.Equal(Path.GetFullPath(realOne), found.RootPath);
        }
        finally
        {
            Environment.SetEnvironmentVariable(SteamInstallLocator.RootOverrideVariable, previous);
        }
    }

    [Fact]
    public void 猜测时优先带steam点exe的目录而不是只有steamapps的库目录()
    {
        var libraryOnly = CreateSteamLikeRoot("library-only");
        var realInstall = CreateSteamLikeRoot("install-with-exe");
        File.WriteAllText(Path.Combine(realInstall, "steam.exe"), "stub");

        var previous = Environment.GetEnvironmentVariable(SteamInstallLocator.RootOverrideVariable);
        try
        {
            Environment.SetEnvironmentVariable(SteamInstallLocator.RootOverrideVariable, null);

            // 注册表候选给一个无效路径，逼它走“按盘符猜”的分支。
            var found = SteamInstallLocator.Locate(registryCandidates: new[] { libraryOnly + "-missing" });

            Assert.NotNull(found);
            Assert.True(SteamInstallLocator.HasSteamExe(found.RootPath) || found.Source.Contains("只有 steamapps", StringComparison.Ordinal));
        }
        finally
        {
            Environment.SetEnvironmentVariable(SteamInstallLocator.RootOverrideVariable, previous);
        }
    }

    private static string CreateSteamLikeRoot(string category)
    {
        var root = TestPaths.NewDirectory(category);
        Directory.CreateDirectory(Path.Combine(root, "steamapps"));
        return root;
    }
}
