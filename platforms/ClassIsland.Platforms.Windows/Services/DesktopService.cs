using ClassIsland.Core;
using ClassIsland.Helpers;
using ClassIsland.Platforms.Abstraction.Services;
using WindowsShortcutFactory;

namespace ClassIsland.Platform.Windows.Services;

public class DesktopService : IDesktopService
{
    public bool IsAutoStartEnabled
    {
        get => File.Exists(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "ClassIsland.lnk"));
        set
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "ClassIsland.lnk");
            if (value)
            {
                using var shortcut = new WindowsShortcut();
                shortcut.Path = AppBase.ExecutingEntrance;
                shortcut.Arguments = "--autostartup";
                shortcut.WorkingDirectory = Path.GetDirectoryName(AppBase.ExecutingEntrance);
                shortcut.Save(path);
            }
            else
            {
                // 快捷方式可能已被其它程序删除，File.Delete 在文件不存在时会抛出异常
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            
        }
    }
    public bool IsUrlSchemeRegistered{
        get => UriProtocolRegisterHelper.IsRegistered();
        set
        {
            if (value)
            {
                UriProtocolRegisterHelper.Register();
            }
            else
            {
                UriProtocolRegisterHelper.UnRegister();
            }
        }
    }
}