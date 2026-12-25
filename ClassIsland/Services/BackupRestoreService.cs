using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;

namespace ClassIsland.Services;

public static class BackupRestoreService
{
    private static readonly string[] RestorableEntries = ["Settings.json", "Config", "Profiles"];
    private static readonly string[] ReplacedEntries = ["Settings.json", "Settings.json.bak", "Config", "Profiles"];
    private const string IncrementalConflictMessage =
        "增量恢复遇到同名路径冲突：备份中的某一项是文件，而当前数据中的对应路径是目录，或相反。为避免删除当前独有的数据，恢复已取消，当前数据未作改动。请整理该路径或改用完整恢复。";

    /// <summary>
    /// 恢复备份。recoverMode 为 0 时增量恢复，为 1 时完整恢复。
    /// 备份会先解压到暂存目录并校验，提交失败时回滚现有数据。
    /// </summary>
    public static void Restore(string backupPath, string appRoot, int recoverMode)
    {
        if (recoverMode is not (0 or 1))
        {
            throw new ArgumentOutOfRangeException(nameof(recoverMode));
        }

        var staging = Path.Combine(appRoot, $".recovery-staging-{Guid.NewGuid():N}");
        Directory.CreateDirectory(staging);
        try
        {
            StageBackup(backupPath, staging);
            EnsureHasRestorableContent(staging);

            if (recoverMode == 0)
            {
                foreach (var name in RestorableEntries)
                {
                    // 增量恢复：以备份中的文件为准，同时保留当前独有的文件。
                    CopyMissing(Path.Combine(appRoot, name), Path.Combine(staging, name));
                }
            }

            Commit(staging, appRoot, recoverMode == 1);
        }
        finally
        {
            TryDeleteDirectory(staging);
        }
    }

    private static void StageBackup(string backupPath, string staging)
    {
        if (Directory.Exists(backupPath))
        {
            CopyDirectory(backupPath, staging);
            return;
        }

        if (File.Exists(backupPath) && string.Equals(Path.GetExtension(backupPath), ".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var archive = ZipFile.OpenRead(backupPath);
            archive.ExtractToDirectory(staging, true);
            return;
        }

        throw new InvalidDataException("所选项目不是有效的 ClassIsland 备份。请选择备份生成的 .zip 文件或备份目录。");
    }

    private static void EnsureHasRestorableContent(string staging)
    {
        var settingsPath = Path.Combine(staging, "Settings.json");
        if (Directory.Exists(settingsPath) || File.Exists(Path.Combine(staging, "Config")) ||
            File.Exists(Path.Combine(staging, "Profiles")))
        {
            throw new InvalidDataException("所选备份中的设置、配置或档案格式无效，当前数据未作改动。");
        }

        if (File.Exists(settingsPath))
        {
            try
            {
                using var settings = JsonDocument.Parse(File.ReadAllText(settingsPath));
                if (settings.RootElement.ValueKind != JsonValueKind.Object)
                {
                    throw new JsonException("Settings.json root is not an object.");
                }
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException("所选备份中的 Settings.json 不是有效的设置文件，当前数据未作改动。", exception);
            }
        }

        if (!RestorableEntries.Any(name => ExistsAny(Path.Combine(staging, name))))
        {
            throw new InvalidDataException("所选备份中没有可恢复的 ClassIsland 设置、配置或档案，当前数据未作改动。");
        }
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
        }

        foreach (var directory in Directory.EnumerateDirectories(source))
        {
            CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
        }
    }

    private static void CopyMissing(string source, string destination)
    {
        if (File.Exists(source))
        {
            if (Directory.Exists(destination))
            {
                throw new InvalidDataException(IncrementalConflictMessage);
            }

            if (!File.Exists(destination))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(source, destination);
            }
            return;
        }

        if (!Directory.Exists(source))
        {
            return;
        }

        if (File.Exists(destination))
        {
            throw new InvalidDataException(IncrementalConflictMessage);
        }

        Directory.CreateDirectory(destination);
        foreach (var entry in Directory.EnumerateFileSystemEntries(source))
        {
            CopyMissing(entry, Path.Combine(destination, Path.GetFileName(entry)));
        }
    }

    private static void Commit(string staging, string appRoot, bool isFullRestore)
    {
        var rollback = Path.Combine(appRoot, $".recovery-rollback-{Guid.NewGuid():N}");
        var moved = new List<string>();
        var installed = new List<string>();
        Directory.CreateDirectory(rollback);
        try
        {
            foreach (var name in ReplacedEntries)
            {
                if (!isFullRestore && !RestorableEntries.Contains(name))
                {
                    continue;
                }

                var live = Path.Combine(appRoot, name);
                if (ExistsAny(live))
                {
                    Move(live, Path.Combine(rollback, name));
                    moved.Add(name);
                }
            }

            foreach (var name in RestorableEntries)
            {
                var staged = Path.Combine(staging, name);
                if (ExistsAny(staged))
                {
                    var live = Path.Combine(appRoot, name);
                    Move(staged, live);
                    installed.Add(name);
                }
            }
        }
        catch (Exception commitException)
        {
            var rollbackErrors = new List<Exception>();
            foreach (var name in installed.AsEnumerable().Reverse())
            {
                try
                {
                    Delete(Path.Combine(appRoot, name));
                }
                catch (Exception exception)
                {
                    rollbackErrors.Add(exception);
                }
            }

            foreach (var name in moved.AsEnumerable().Reverse())
            {
                try
                {
                    Move(Path.Combine(rollback, name), Path.Combine(appRoot, name));
                }
                catch (Exception exception)
                {
                    rollbackErrors.Add(exception);
                }
            }

            if (rollbackErrors.Count > 0)
            {
                rollbackErrors.Insert(0, commitException);
                throw new AggregateException($"恢复备份失败，且恢复原数据时发生错误。原数据保留在“{rollback}”，请勿删除。", rollbackErrors);
            }

            TryDeleteDirectory(rollback);
            throw;
        }

        TryDeleteDirectory(rollback);
    }

    private static bool ExistsAny(string path) => File.Exists(path) || Directory.Exists(path);

    private static void Move(string source, string destination)
    {
        if (Directory.Exists(source))
        {
            Directory.Move(source, destination);
        }
        else
        {
            File.Move(source, destination);
        }
    }

    private static void Delete(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, true);
        }
        else if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
