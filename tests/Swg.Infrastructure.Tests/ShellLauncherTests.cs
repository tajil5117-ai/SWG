using Swg.Infrastructure.Windows;

namespace Swg.Infrastructure.Tests;

/// <summary>ShellLauncher 只放行 http/https，别的一律拒绝；不真的去开浏览器。</summary>
public sealed class ShellLauncherTests
{
    [Theory]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("javascript:alert(1)")]
    [InlineData("ms-settings:about")]
    [InlineData("not a url")]
    [InlineData("")]
    public void 非http链接被拒绝并给出原因(string url)
    {
        var launcher = new ShellLauncher();

        var opened = launcher.TryOpenUrl(url, out var error);

        Assert.False(opened);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void 目录不存在时如实返回失败()
    {
        var launcher = new ShellLauncher();

        var opened = launcher.TryOpenDirectory(@"Z:\SWG-not-exists-0921", out var error);

        Assert.False(opened);
        Assert.Equal("目录不存在", error);
    }
}
