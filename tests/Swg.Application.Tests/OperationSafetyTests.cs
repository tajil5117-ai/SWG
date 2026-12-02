using Swg.Application.Rules;

namespace Swg.Application.Tests;

public sealed class OperationSafetyTests
{
    [Theory]
    [InlineData(OperationLevel.ReadOnly)]
    [InlineData(OperationLevel.PreAuthorized)]
    public void L0与L1_无需确认即可执行(OperationLevel level)
    {
        Assert.True(level.CanRunWithoutConfirmation());
        Assert.False(level.RequiresUserConfirmation());
    }

    [Fact]
    public void L2_必须用户确认_且不属于预授权()
    {
        Assert.False(OperationLevel.RequiresConfirmation.CanRunWithoutConfirmation());
        Assert.True(OperationLevel.RequiresConfirmation.RequiresUserConfirmation());
        Assert.False(OperationLevel.RequiresConfirmation.IsForbidden());
    }

    [Fact]
    public void L3_是禁止项_不得被当成需要确认()
    {
        Assert.True(OperationLevel.Forbidden.IsForbidden());
        Assert.False(OperationLevel.Forbidden.CanRunWithoutConfirmation());
        Assert.False(OperationLevel.Forbidden.RequiresUserConfirmation());
    }
}
