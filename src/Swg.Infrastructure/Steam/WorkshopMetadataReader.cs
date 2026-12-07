using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Swg.Application.Abstractions;

namespace Swg.Infrastructure.Steam;

/// <summary>
/// 从创意工坊内容目录读展示信息：优先作者自己写的名字（descriptor.mod / project.xml / Info.json / About.xml），
/// 其次是目录里的缩略图（thumbnail / preview / icon / logo）。读不到就返回 null，让界面显示“工坊物品 id”。
/// </summary>
public sealed partial class WorkshopMetadataReader : IModMetadataReader
{
    /// <summary>
    /// 各游戏作者自己写的名字文件，按可信度排序：Paradox 的 descriptor.mod、DD 的 project.xml、
    /// Isaac 的 metadata.xml、7DTD 的 modinfo.xml、UE/Unity 的 Info.json / manifest.json。
    /// 名字文件不一定在根目录（Palworld 放在子目录里），所以先浅层扫，再按目录深度和这里的顺序取。
    /// </summary>
    private static readonly string[] NameFiles =
    [
        "descriptor.mod", "project.xml", "metadata.xml", "modinfo.xml",
        "Info.json", "info.json", "mod.json", "manifest.json", "info.xml", "mod.desc",
    ];

    private static readonly HashSet<string> NameFileSet = new(NameFiles, StringComparer.OrdinalIgnoreCase);

    /// <summary>只有一个二进制文件时，作者给的文件名本身是可用的名字；这些通用名不算。</summary>
    private static readonly HashSet<string> GenericFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "mod", "main", "lib", "library", "core", "assembly", "plugin", "test",
    };

    private static readonly string[] IconHints = ["thumbnail", "preview", "icon", "logo", "cover"];

    public ModPresentation Read(string contentDirectory)
    {
        if (string.IsNullOrWhiteSpace(contentDirectory) || !Directory.Exists(contentDirectory))
        {
            return new ModPresentation(null, null);
        }

        return new ModPresentation(ReadName(contentDirectory), ReadIcon(contentDirectory));
    }

    private static string? ReadName(string directory)
    {
        foreach (var path in CandidateNameFiles(directory))
        {
            var text = TryRead(path);
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            var name = path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                ? FromJson(text)
                : FromText(text);
            if (!string.IsNullOrWhiteSpace(name))
            {
                return name.Trim();
            }
        }

        return ReadBinaryHint(directory);
    }

    /// <summary>浅层（最多 3 层）收集名字文件，先按目录深度、再按 NameFiles 的顺序排。</summary>
    private static IEnumerable<string> CandidateNameFiles(string directory)
    {
        var candidates = new List<(int Depth, int Rank, string Path)>();

        foreach (var path in EnumerateShallow(directory, 3))
        {
            var file = Path.GetFileName(path);
            var rank = Array.FindIndex(NameFiles, name => name.Equals(file, StringComparison.OrdinalIgnoreCase));
            var depth = DepthOf(directory, path);
            if (rank < 0)
            {
                // About/About.xml 大小写各版本都有，按“父目录叫 About”认。
                var isAbout = file.Equals("About.xml", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(Path.GetFileName(Path.GetDirectoryName(path)), "About", StringComparison.OrdinalIgnoreCase);
                if (isAbout)
                {
                    rank = NameFiles.Length;
                }
                else if (depth <= 1 && file.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                {
                    // Palworld 这类模组把元数据放在 <模组名>/<模组名>.json，文件名不固定；
                    // 未知 json 只在一层以内、且要求里面真有 name/title 字符串（见 FromJson）才采用。
                    rank = NameFiles.Length + 1;
                }
                else
                {
                    continue;
                }
            }

            candidates.Add((depth, rank, path));
        }

        return candidates
            .OrderBy(candidate => candidate.Depth)
            .ThenBy(candidate => candidate.Rank)
            .Select(candidate => candidate.Path);
    }

    private static int DepthOf(string root, string path)
    {
        var relative = Path.GetRelativePath(root, path);
        return relative.Count(c => c == Path.DirectorySeparatorChar);
    }

    /// <summary>
    /// 没有文本元数据时退回文件名：只在根目录恰好一个 jar/dll 时使用（StS 的 BaseMod.jar、Cities 的单文件模组）。
    /// 多个二进制文件时无法判断哪个代表模组，宁可返回 null。
    /// </summary>
    private static string? ReadBinaryHint(string directory)
    {
        List<string> binaries;
        try
        {
            binaries = Directory.EnumerateFiles(directory)
                .Where(path => path.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)
                    || path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        if (binaries.Count != 1)
        {
            return null;
        }

        var name = Path.GetFileNameWithoutExtension(binaries[0]).Trim();
        return name.Length >= 3 && !GenericFileNames.Contains(name) ? name : null;
    }

    private static string? FromText(string text)
    {
        var descriptor = DescriptorName().Match(text);
        if (descriptor.Success)
        {
            return descriptor.Groups[1].Value;
        }

        var title = TitleTag().Match(text);
        if (title.Success)
        {
            return title.Groups[1].Value;
        }

        var nameTag = NameTag().Match(text);
        return nameTag.Success ? nameTag.Groups[1].Value : null;
    }

    private static string? FromJson(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });

            // 根节点不是对象（数组/字符串/数字）时 TryGetProperty 会抛 InvalidOperationException，
            // 那只是一个模组的名字读不出来，不该把整次扫描掀翻；这里直接当作“没有名字”。
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            foreach (var key in new[] { "name", "Name", "displayName", "DisplayName", "ModName", "modName", "title", "Title", "mod_name" })
            {
                if (document.RootElement.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String)
                {
                    var candidate = value.GetString();
                    if (!string.IsNullOrWhiteSpace(candidate))
                    {
                        return candidate;
                    }
                }
            }
        }
        catch (JsonException)
        {
        }
        catch (InvalidOperationException)
        {
        }

        return null;
    }

    private static string? ReadIcon(string directory)
    {
        string? best = null;
        long bestScore = long.MinValue;

        foreach (var path in EnumerateShallow(directory, 3))
        {
            var extension = Path.GetExtension(path);
            if (!extension.Equals(".png", StringComparison.OrdinalIgnoreCase) &&
                !extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) &&
                !extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var file = Path.GetFileNameWithoutExtension(path);
            if (file.Contains("empty", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            long size;
            try
            {
                size = new FileInfo(path).Length;
            }
            catch (IOException)
            {
                continue;
            }

            if (size < 1500)
            {
                continue;
            }

            var hintRank = IconHints.Select((hint, index) => (hint, index))
                .Where(pair => file.Contains(pair.hint, StringComparison.OrdinalIgnoreCase))
                .Select(pair => IconHints.Length - pair.index)
                .DefaultIfEmpty(0)
                .Max();
            var depthRank = path.Count(c => c == Path.DirectorySeparatorChar);
            // 命中关键词优先，其次浅层目录，最后取更大的文件。
            var score = hintRank * 1_000_000_000L - depthRank * 1_000_000L + Math.Min(size, 900_000L);
            if (score > bestScore)
            {
                bestScore = score;
                best = path;
            }
        }

        return best;
    }

    private static IEnumerable<string> EnumerateShallow(string directory, int depth)
    {
        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(directory);
        }
        catch (IOException)
        {
            yield break;
        }
        catch (UnauthorizedAccessException)
        {
            yield break;
        }

        foreach (var file in files)
        {
            yield return file;
        }

        if (depth <= 1)
        {
            yield break;
        }

        string[] subdirectories;
        try
        {
            subdirectories = Directory.GetDirectories(directory);
        }
        catch (IOException)
        {
            yield break;
        }
        catch (UnauthorizedAccessException)
        {
            yield break;
        }

        foreach (var sub in subdirectories)
        {
            foreach (var file in EnumerateShallow(sub, depth - 1))
            {
                yield return file;
            }
        }
    }

    private static string? TryRead(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    [GeneratedRegex("name\\s*=\\s*\"([^\"]{1,120})\"", RegexOptions.IgnoreCase)]
    private static partial Regex DescriptorName();

    [GeneratedRegex("<Title>([^<]{1,160})</Title>", RegexOptions.IgnoreCase)]
    private static partial Regex TitleTag();

    [GeneratedRegex("<name>([^<]{1,160})</name>", RegexOptions.IgnoreCase)]
    private static partial Regex NameTag();
}
