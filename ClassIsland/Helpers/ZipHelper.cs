using System.IO;
using System.IO.Compression;
using ClassIsland.Core.Helpers;

namespace ClassIsland.Helpers;

/// <summary>
/// 压缩包读写助手方法。
/// </summary>
public static class ZipHelper
{
    /// <summary>
    /// 将压缩包条目名称规范化为 ZIP 规范要求的分隔符 <c>/</c>。
    /// </summary>
    /// <remarks>
    /// ZIP 规范要求条目名称使用 <c>/</c> 作为路径分隔符，但 Windows 上通过 <see cref="Path"/> 生成的
    /// 路径使用 <c>\</c>，直接写入会在 Linux、macOS 上被解压成名称中含 <c>\</c> 的文件，而不是对应的目录结构。
    /// 读取压缩包时同样需要经过此方法，以兼容历史上用 <c>\</c> 写入的压缩包。
    /// </remarks>
    public static string NormalizeEntryName(string entryName) => entryName.Replace('\\', '/');

    /// <summary>
    /// 将压缩包条目解压到目标目录，并阻止条目路径超出目标目录。
    /// </summary>
    public static void ExtractEntry(ZipArchiveEntry entry, string destinationRoot)
    {
        var targetPath = Path.GetFullPath(Path.Combine(destinationRoot, NormalizeEntryName(entry.FullName)));
        if (!PathHelpers.IsSafePath(destinationRoot, targetPath))
        {
            throw new InvalidDataException($"压缩包包含无效路径：{entry.FullName}");
        }

        if (string.IsNullOrEmpty(entry.Name))
        {
            Directory.CreateDirectory(targetPath);
            return;
        }

        var directory = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        entry.ExtractToFile(targetPath, true);
    }

    /// <summary>
    /// 将压缩包解压到目标目录，兼容使用 <c>\</c> 作为路径分隔符的压缩包。
    /// </summary>
    public static void ExtractToDirectory(string archivePath, string destinationDirectory)
    {
        Directory.CreateDirectory(destinationDirectory);
        using var archive = ZipFile.OpenRead(archivePath);
        foreach (var entry in archive.Entries)
        {
            ExtractEntry(entry, destinationDirectory);
        }
    }
}
