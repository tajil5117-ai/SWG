using System.IO;

namespace Swg.Infrastructure.Data;

/// <summary>
/// 数据库位置与连接参数（《06 技术架构》§6.1）。
/// 数据库固定放在用户级数据目录，绝不写安装目录。
/// </summary>
public sealed record DatabaseOptions(string DatabasePath, int BusyTimeoutMs = 5000)
{
    public static DatabaseOptions ForDataRoot(string dataRoot)
        => new(Path.Combine(dataRoot, "swg.db"));

    public string Directory => Path.GetDirectoryName(DatabasePath) ?? ".";
}
