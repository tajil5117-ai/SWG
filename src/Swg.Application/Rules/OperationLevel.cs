namespace Swg.Application.Rules;

/// <summary>
/// 操作安全等级，依据《09 AI 开发规则》§6 与《06 技术架构》§9。
/// L0 只读自动、L1 预授权自动、L2 用户确认、L3 禁止实现。
/// </summary>
public enum OperationLevel
{
    ReadOnly = 0,

    PreAuthorized = 1,

    RequiresConfirmation = 2,

    Forbidden = 3,
}
