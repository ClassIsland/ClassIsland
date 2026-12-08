using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Platform;
using ClassIsland.Core;
using Mono.Unix;
using WindowsShortcutFactory;

namespace ClassIsland.Helpers;

public static class ShortcutHelpers
{
    public static async Task CreateDesktopShortcutAsync()
    {
        if (OperatingSystem.IsWindows())
        {
            var desktopPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                "ClassIsland.lnk");

            using var shortcut = new WindowsShortcut();
            shortcut.Path = AppBase.ExecutingEntrance;
            shortcut.WorkingDirectory = Path.GetDirectoryName(AppBase.ExecutingEntrance);
            shortcut.Save(desktopPath);
        }
        else if (OperatingSystem.IsLinux())
        {
            var desktopPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                "ClassIsland.desktop");

            await CreateFreedesktopShortcutAsync(desktopPath, false);
            await CopyFreeDesktopIconAsync();
        }
    }

    public static async Task CreateStartMenuShortcutAsync()
    {
        if (OperatingSystem.IsWindows())
        {
            var startMenuPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                "ClassIsland.lnk");

            using var shortcut = new WindowsShortcut();
            shortcut.Path = AppBase.ExecutingEntrance;
            shortcut.WorkingDirectory = Path.GetDirectoryName(AppBase.ExecutingEntrance);
            shortcut.Save(startMenuPath);
        }
        else if (OperatingSystem.IsLinux())
        {
            var startMenuPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".local/share/applications/cn.classisland.app.desktop");

            await CreateFreedesktopShortcutAsync(startMenuPath, false);
            await CopyFreeDesktopIconAsync();
        }
    }
    
    public static async Task CreateClassSwapShortcutAsync(string path="")
    {
        var desktopPath = string.IsNullOrEmpty(path) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "快捷换课.url") : path;
        var stream = AssetLoader.Open(new Uri("avares://ClassIsland/Assets/ShortcutTemplates/ClassSwap.url"));

        await File.WriteAllTextAsync(desktopPath, await new StreamReader(stream).ReadToEndAsync());
    }

    public static async Task CreateFreedesktopShortcutAsync(string path = "", bool isAutostart = false)
    {
        var targetPath = string.IsNullOrEmpty(path)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".local/share/applications/cn.classisland.app.desktop") : path;

        if (AppBase.Current.PackagingType == "deb")
        {
            // deb 安装版的桌面文件 Exec 行参数是 --uri %u，
            // 自启动时必须改成 --autostartup，否则开机时会带着无效的 URI 参数启动
            const string DebDesktopFilePath = "/usr/share/applications/cn.classisland.app.desktop";
            if (!File.Exists(DebDesktopFilePath))
            {
                throw new FileNotFoundException("找不到 ClassIsland 的桌面文件。", DebDesktopFilePath);
            }

            var debRaw = await File.ReadAllTextAsync(DebDesktopFilePath);
            var debArgs = isAutostart ? "--autostartup" : "--uri %u";
            await File.WriteAllTextAsync(targetPath, debRaw.Replace("--uri %u", debArgs));
            SetUnixExecutePermission(targetPath);
            return;
        }

        var raw = await new StreamReader(
                AssetLoader.Open(new Uri("avares://ClassIsland/Assets/ShortcutTemplates/cn.classisland.app.desktop")))
            .ReadToEndAsync();
        var args = isAutostart ? "--autostartup" : "--uri %u";
        var final = string.Format(raw, AppBase.AppVersion, AppBase.ExecutingEntrance, args);
        await File.WriteAllTextAsync(targetPath, final);
        SetUnixExecutePermission(targetPath);
    }

    public static async Task CopyFreeDesktopIconAsync()
    {
        if (AppBase.Current.PackagingType is "folder" or "folderClassic") // 仅在绿色版下才需要手动复制图标，安装版应当由安装程序将图标复制到系统目录。)
        {
            var iconsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "icons/hicolor/128x128/apps/");
            if (!Directory.Exists(iconsDir))
            {
                Directory.CreateDirectory(iconsDir);
            }

            await using var src = AssetLoader.Open(new Uri("avares://ClassIsland/Assets/FreedesktopIcons/AppLogo@128w.png"));
            await using var file = File.OpenWrite(Path.Combine(iconsDir, "classisland.png"));
            await src.CopyToAsync(file);
        }
    }

    public static void SetUnixExecutePermission(string path)
    {
        if (!OperatingSystem.IsLinux()) 
            return;
        var unixFileInfo = new UnixFileInfo(path);
        unixFileInfo.FileAccessPermissions |= FileAccessPermissions.UserExecute | FileAccessPermissions.GroupExecute |
                                              FileAccessPermissions.OtherExecute;
    }
}