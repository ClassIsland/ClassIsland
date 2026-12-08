using System.Threading.Tasks;
using ClassIsland.Helpers;
using ClassIsland.Platforms.Abstraction.Services;
using ClassIsland.Shared;
using Microsoft.Extensions.Logging;

namespace ClassIsland.Platforms.Linux.Services;

public class DesktopService : IDesktopService
{
    private static string StartupPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        ".config/autostart/cn.classisland.app.desktop");
    
    public bool IsAutoStartEnabled
    {
        get =>
            File.Exists(StartupPath);
        set
        {
            try
            {
                var startupPath = StartupPath;
                if (!Path.Exists(Path.GetDirectoryName(startupPath)))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(startupPath) ?? "");
                }
                if (value)
                {
                    // 必须等待写入完成，否则 getter 会立刻读到旧状态，开关看起来会「回弹」；
                    // 这里用 Task.Run 包裹，避免在 UI 线程上同步等待时与 await 续体产生死锁
                    Task.Run(() => ShortcutHelpers.CreateFreedesktopShortcutAsync(startupPath, true))
                        .GetAwaiter().GetResult();
                } else if (File.Exists(startupPath))
                {
                    File.Delete(startupPath);
                }
            }
            catch (Exception e)
            {
                IAppHost.TryGetService<ILogger<DesktopService>>()?.LogError(e, "无法设置自启动项目：{} ({})", StartupPath, value);
            }
        }
    }

    public bool IsUrlSchemeRegistered
    {
        get => false;set{} 
    }
}