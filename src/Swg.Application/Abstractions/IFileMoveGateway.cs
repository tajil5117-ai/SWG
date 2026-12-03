namespace Swg.Application.Abstractions;

/// <summary>
/// 改名/移动文件的唯一入口。恢复流程要把原文件改名留档、把临时文件顶上去，
/// 这类操作集中在这里，才能被审计脚本盯住、被日志记录。
/// </summary>
public interface IFileMoveGateway
{
    bool TryMove(string sourcePath, string targetPath, out string? errorCode);
}
