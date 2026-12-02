namespace Swg.Application.Rules;

/// <summary>
/// 等级判定。业务层只能依据该结果决定"能否不经确认就做"，
/// 任何降低等级的写法都属于修改已确认的业务规则。
/// </summary>
public static class OperationSafety
{
    public static bool CanRunWithoutConfirmation(this OperationLevel level)
        => level is OperationLevel.ReadOnly or OperationLevel.PreAuthorized;

    public static bool RequiresUserConfirmation(this OperationLevel level)
        => level is OperationLevel.RequiresConfirmation;

    public static bool IsForbidden(this OperationLevel level)
        => level is OperationLevel.Forbidden;
}
