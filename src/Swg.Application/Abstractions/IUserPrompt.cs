namespace Swg.Application.Abstractions;

/// <summary>
/// 需要用户点头才能继续的二次确认。停用与删除模组都要问，
/// 表现层不直接弹框，业务层也不认识 MessageBox，靠这个接口隔开。
/// </summary>
public interface IUserPrompt
{
    bool Confirm(string title, string message);
}
