namespace Swg.Domain.Model;

/// <summary>
/// 六维状态之一：订阅维度（《02 模组生命周期与资料库规范》§四）。
/// 六维各自独立，禁止合并成单一"总体状态"（REQ-01 / UI-04）。
/// </summary>
public enum SubscriptionState
{
    Unknown = 0,
    Subscribed = 1,
    Unsubscribed = 2,

    /// <summary>外部导入的模组没有 Steam 订阅概念，不得显示成"未订阅"。</summary>
    NotApplicable = 3,
}
