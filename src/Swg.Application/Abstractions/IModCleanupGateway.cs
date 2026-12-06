namespace Swg.Application.Abstractions;

/// <summary>
/// 目录级移动与删除的唯一入口。用于"停用模组"（整目录挪到隔离区）和"删除模组"。
/// 和文件级网关分开，是因为这两件事的影响面最大：整目录操作必须能被审计脚本单独盯住。
/// </summary>
public interface IModCleanupGateway
{
    /// <summary>整目录移动。目标已存在必须失败，绝不合并、绝不覆盖。</summary>
    bool TryMoveDirectory(string sourcePath, string targetPath, out string? errorCode);

    /// <summary>整目录删除（含子目录）。调用方负责二次确认。</summary>
    bool TryDeleteDirectory(string path, out string? errorCode);
}
