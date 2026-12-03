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
    private static readonly string[] NameFiles =
    [
        "descriptor.mod", "project.xml", "Info.json", "info.json",
        "mod.json", "manifest.json", "About/About.xml", "about/About.xml",
    ];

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
        foreach (var relative in NameFiles)
        {
            var path = Path.Combine(directory, relative.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path))
            {
                continue;
            }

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

        return null;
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
            foreach (var key in new[] { "name", "Name", "displayName", "DisplayName", "ModName", "modName" })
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
