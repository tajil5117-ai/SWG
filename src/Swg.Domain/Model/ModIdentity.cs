namespace Swg.Domain.Model;

/// <summary>
/// 模组身份：AppID + Workshop Item ID。
/// 依据《01 核心保护系统》身份标识规则——名称不得作为身份，身份必须由这两个数字构成。
/// </summary>
public readonly record struct ModIdentity
{
    private ModIdentity(long appId, long workshopId)
    {
        AppId = appId;
        WorkshopId = workshopId;
    }

    public long AppId { get; }

    public long WorkshopId { get; }

    public static ModIdentity Create(long appId, long workshopId)
    {
        if (appId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(appId), appId, "AppID 必须为正整数。");
        }

        if (workshopId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(workshopId), workshopId, "Workshop ID 必须为正整数。");
        }

        return new ModIdentity(appId, workshopId);
    }

    public override string ToString() => $"{AppId}/{WorkshopId}";
}
