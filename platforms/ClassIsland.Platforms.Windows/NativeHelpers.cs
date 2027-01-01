using System.ComponentModel;
using System.Runtime.InteropServices;

namespace ClassIsland.Platform.Windows;

public static class NativeHelpers
{
    public static unsafe PWSTR BuildPWSTR(int bufferSize, out nint ptr)
    {
        ptr = Marshal.AllocHGlobal(bufferSize * sizeof(char));
        // 清零缓冲区，避免 Win32 API 失败时读取未初始化的内存。
        new Span<byte>((void*)ptr, bufferSize * sizeof(char)).Clear();
        return new PWSTR((char*)ptr.ToPointer());
    }

    public static void ThrowIfUnSuccess(int result)
    {
        if (result != 0)
        {
            throw new Win32Exception(result);
        }
    }
}