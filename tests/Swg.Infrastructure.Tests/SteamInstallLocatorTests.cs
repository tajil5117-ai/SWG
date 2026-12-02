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

    private static string CreateSteamLikeRoot(string category)
    {
        var root = TestPaths.NewDirectory(category);
        Directory.CreateDirectory(Path.Combine(root, "steamapps"));
        return root;
    }
}
