using Swg.Domain.Model;

namespace Swg.Domain.Tests;

public sealed class ModIdentityTests
{
    [Fact]
    public void Create_合法ID_返回同一身份()
    {
        var id = ModIdentity.Create(730, 3_271_989_739L);

        Assert.Equal(730, id.AppId);
        Assert.Equal(3_271_989_739L, id.WorkshopId);
        Assert.Equal("730/3271989739", id.ToString());
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-1, 1)]
    [InlineData(730, 0)]
    [InlineData(730, -5)]
    public void Create_非正整数_抛参数越界(long appId, long workshopId)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ModIdentity.Create(appId, workshopId));
    }

    [Fact]
    public void 相同数字身份相等_不同ID不相等()
    {
        Assert.Equal(ModIdentity.Create(730, 42), ModIdentity.Create(730, 42));
        Assert.NotEqual(ModIdentity.Create(730, 42), ModIdentity.Create(730, 43));
        Assert.NotEqual(ModIdentity.Create(730, 42), ModIdentity.Create(731, 42));
    }
}
