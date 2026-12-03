namespace Swg.Application.Abstractions;

/// <summary>打开资源管理器/日志目录这类外壳动作；失败返回原因而不是抛给界面。</summary>
public interface IShellLauncher
{
    bool TryOpenDirectory(string path, out string? error);
}
