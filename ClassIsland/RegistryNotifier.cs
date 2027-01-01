using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;

namespace ClassIsland;

[SupportedOSPlatform("windows")]
public class RegistryNotifier : IDisposable
{
    [DllImport("advapi32.dll", EntryPoint = "RegNotifyChangeKeyValue")]
    private static extern int RegNotifyChangeKeyValue(IntPtr hKey, bool bWatchSubtree, int dwNotifyFilter, int hEvent, bool fAsynchronus);
    [DllImport("advapi32.dll", EntryPoint = "RegOpenKey")]
    private static extern int RegOpenKey(uint hKey, string lpSubKey, ref IntPtr phkResult);
    [DllImport("advapi32.dll", EntryPoint = "RegCloseKey")]
    private static extern int RegCloseKey(IntPtr hKey);
    public static uint HKEY_CLASSES_ROOT = 0x80000000;
    public static uint HKEY_CURRENT_USER = 0x80000001;
    public static uint HKEY_LOCAL_MACHINE = 0x80000002;
    public static uint HKEY_USERS = 0x80000003;
    public static uint HKEY_PERFORMANCE_DATA = 0x80000004;
    public static uint HKEY_CURRENT_CONFIG = 0x80000005;
    private static uint HKEY_DYN_DATA = 0x80000006;
    private static int REG_NOTIFY_CHANGE_NAME = 0x1;
    private static int REG_NOTIFY_CHANGE_ATTRIBUTES = 0x2;
    private static int REG_NOTIFY_CHANGE_LAST_SET = 0x4;
    private static int REG_NOTIFY_CHANGE_SECURITY = 0x8;
    /// <summary>
    /// 打开的注册表句柄
    /// </summary>
    private IntPtr _OpenIntPtr = IntPtr.Zero;

    public delegate void RegistryKeyUpdatedHandler();


    public event RegistryKeyUpdatedHandler? RegistryKeyUpdated;
    private bool _isWorking = false;

    private Task UpdatingTask
    {
        get;
    }

    private async void UpdateMain()
    {
        while (_isWorking)
        {
            var handle = _OpenIntPtr;
            if (handle == IntPtr.Zero)
            {
                break;
            }

            var result = RegNotifyChangeKeyValue(handle, true,
                REG_NOTIFY_CHANGE_ATTRIBUTES +
                REG_NOTIFY_CHANGE_LAST_SET +
                REG_NOTIFY_CHANGE_NAME +
                REG_NOTIFY_CHANGE_SECURITY,
                0,
                false
            );
            if (result != 0)
            {
                // 句柄已关闭或发生错误，结束监听。
                break;
            }
            RegistryKeyUpdated?.Invoke();
            Debug.WriteLine("Updated.");
        }
    }

    public RegistryNotifier(uint root, string path)
    {
        UpdatingTask = new Task(UpdateMain);
        if (RegOpenKey(root, path, ref _OpenIntPtr) != 0)
        {
            _OpenIntPtr = IntPtr.Zero;
        }
    }

    public void Start()
    {
        if (_OpenIntPtr == IntPtr.Zero)
        {
            return;
        }
        _isWorking = true;
        if (UpdatingTask.Status == TaskStatus.Created)
        {
            UpdatingTask.Start();
        }
    }

    public void Stop()
    {
        _isWorking = false;
    }

    public void Dispose()
    {
        _isWorking = false;
        var handle = Interlocked.Exchange(ref _OpenIntPtr, IntPtr.Zero);
        if (handle != IntPtr.Zero)
        {
            RegCloseKey(handle);
        }
        GC.SuppressFinalize(this);
    }

    ~RegistryNotifier()
    {
        var handle = _OpenIntPtr;
        if (handle != IntPtr.Zero)
        {
            RegCloseKey(handle);
        }
    }
}