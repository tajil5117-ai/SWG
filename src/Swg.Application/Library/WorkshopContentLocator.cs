using Swg.Application.Abstractions;

namespace Swg.Application.Library;

/// <summary>
/// 把"档案 + 副本登记"还原成 Workshop 内容目录。三个地方要用（保护、备份、恢复），
/// 各写一遍必然出现三套拼接规则，所以只留这一份。
/// </summary>
public sealed class WorkshopContentLocator(IModCopyRepository copies, ILibraryRootRepository roots, IFileTree files)
{
    public string? Find(long modId, long appId, long workshopId)
    {
        var list = copies.ListByModAsync(modId, CancellationToken.None).GetAwaiter().GetResult();
        var rootList = roots.ListAsync(CancellationToken.None).GetAwaiter().GetResult();

        foreach (var copy in list)
        {
            if (copy.RelativePath.Length == 0)
            {
                continue;
            }

            var root = rootList.FirstOrDefault(item => item.Id == copy.LibraryRootId);
            if (root is null)
            {
                continue;
            }

            var candidate = Path.Combine(
                root.Path,
                "steamapps",
                "workshop",
                "content",
                appId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                workshopId.ToString(System.Globalization.CultureInfo.InvariantCulture));

            if (files.DirectoryExists(candidate))
            {
                // 统一成绝对路径 + 规范化分隔符：库根可能是 "D:/x" 而相对路径带 "\"，
                // 混用会让后续同一目录的比较失效。
                return Path.GetFullPath(candidate);
            }
        }

        return null;
    }
}
