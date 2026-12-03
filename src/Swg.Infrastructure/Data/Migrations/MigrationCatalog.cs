using System.Reflection;

namespace Swg.Infrastructure.Data.Migrations;

/// <summary>一个版本化迁移脚本（V001__init.sql 这类命名，嵌入程序集）。</summary>
public sealed record Migration(int Version, string Name, string Sql);

/// <summary>
/// 从嵌入资源加载迁移脚本。脚本命名规范 V{版本}__{名称}.sql（《06 技术架构》§6.3）。
/// </summary>
public static class MigrationCatalog
{
    private const string Prefix = "Swg.Infrastructure.Data.Migrations.V";

    public static IReadOnlyList<Migration> FromAssembly(Assembly? assembly = null)
    {
        assembly ??= typeof(MigrationCatalog).Assembly;
        var migrations = new List<Migration>();

        foreach (var resource in assembly.GetManifestResourceNames())
        {
            if (!resource.StartsWith(Prefix, StringComparison.Ordinal) ||
                !resource.EndsWith(".sql", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var body = resource[Prefix.Length..^4];
            var separator = body.IndexOf("__", StringComparison.Ordinal);
            if (separator <= 0 || !int.TryParse(body[..separator], out var version))
            {
                throw new InvalidOperationException($"迁移脚本命名不合法：{resource}");
            }

            var name = body[(separator + 2)..];
            using var stream = assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidOperationException($"无法读取迁移脚本：{resource}");
            using var reader = new StreamReader(stream);
            migrations.Add(new Migration(version, name, reader.ReadToEnd()));
        }

        migrations.Sort((left, right) => left.Version.CompareTo(right.Version));

        var duplicated = migrations
            .GroupBy(migration => migration.Version)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicated is not null)
        {
            throw new InvalidOperationException($"迁移版本重复：V{duplicated.Key:000}");
        }

        return migrations;
    }
}
