using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Platform;
using Avalonia.Threading;
using ClassIsland.Platforms.Abstraction.Enums;
using ClassIsland.Platforms.Abstraction.Models;
using ClassIsland.Platforms.Abstraction.Services;
using static ClassIsland.Platforms.Linux.X;

namespace ClassIsland.Platforms.Linux.Services;

public class WindowPlatformService : IWindowPlatformService
{
    private List<EventHandler<ForegroundWindowChangedEventArgs>> _handlers = [];
    
    private nint _display;
    private nint _root;
    private nint _atomActiveWindow;

    private static WindowPlatformService self = null!;
    
    public delegate int XErrorHandlerDelegate(IntPtr display, IntPtr errorEvent);

    private static CancellationToken _stopToken;

    
    private static int XErrorHandler(IntPtr display, IntPtr errorEvent)
    {
        if (display != self?._display)
        {
            return 0;
        }
        Console.WriteLine("X Error occurred");
        // 不要在这里重新打开 X 连接：赋给形参不会生效，且泄漏一个 Display 连接
        return 0;
    }

    private static Delegate _xErrorHandlerDelegate = new XErrorHandlerDelegate(XErrorHandler);
    
    public WindowPlatformService(CancellationToken stopToken)
    {
        _stopToken = stopToken;
        
        XInitThreads();
        
        _display = XOpenDisplay(null);
        self = this;
        
        XExtensions.Init(_display);
        
        XSetErrorHandler(Marshal.GetFunctionPointerForDelegate(_xErrorHandlerDelegate));
        _root = XDefaultRootWindow(_display);
        _atomActiveWindow = XInternAtom(_display, "_NET_ACTIVE_WINDOW", false);
        
    }

    ~WindowPlatformService()
    {
        XCloseDisplay(_display);
    }

    public void PostInit()
    {
        new Task(XEventLoop, _stopToken).Start();
    }
    
    private static void XEventLoop()
    {
        XInitThreads();
        
        var display = XOpenDisplay(null);
        var root = XDefaultRootWindow(display);
        var atomActiveWindow = XInternAtom(display, "_NET_ACTIVE_WINDOW", false);
        XSelectInput(display, root, XEventMask.PropertyChangeMask);
        try
        {
            while (!_stopToken.IsCancellationRequested)
            {
                var status  = XNextEvent(display, out var ev);
                if (status != 0)
                {
                    continue;
                }

                if (ev.type != XEventName.PropertyNotify /* PropertyNotify */)
                    continue;
                // 只关心根窗口上的 _NET_ACTIVE_WINDOW 变化，其它属性的通知与前台窗口无关
                if (ev.PropertyEvent.atom != atomActiveWindow)
                    continue;
                var atom = atomActiveWindow;
                IntPtr actualType;
                int actualFormat;
                ulong nitems, bytesAfter;
                IntPtr propPtr;
                var result = XGetWindowProperty(
                    display,
                    root,
                    atom,
                    0,
                    1,
                    false,
                    nint.Zero,
                    out actualType,
                    out actualFormat,
                    out nitems,
                    out bytesAfter,
                    out propPtr
                );

                // 属性不存在时 XGetWindowProperty 会返回空的 prop，此时不能解引用
                if (result != 0 || propPtr == IntPtr.Zero || nitems == 0)
                {
                    if (propPtr != IntPtr.Zero)
                    {
                        XFree(propPtr);
                    }

                    continue;
                }

                var winId = Marshal.ReadIntPtr(propPtr);
                XFree(propPtr);
                
                _ = Dispatcher.UIThread.InvokeAsync(() =>
                {
                    self.ForegroundWindowHandle = winId;
                    foreach (var handler in self._handlers)
                    {
                        handler.Invoke(self, new ForegroundWindowChangedEventArgs(winId));
                    }
                });
            }
        }
        catch (Exception e)
        {
            Console.WriteLine(e);
        }
    }
    
    public void SetWindowFeature(TopLevel toplevel, WindowFeatures features, bool state)
    {
        var handle = toplevel.TryGetPlatformHandle()?.Handle ?? nint.Zero;
        if (handle == nint.Zero)
        {
            return;
        }
        
        if ((features & WindowFeatures.Transparent) > 0)
        {
            var region = state ? XFixesCreateRegion(_display, 0, 0) : nint.Zero;
            XFixesSetWindowShapeRegion(_display, handle, ShapeInput, 0, 0, region);
            XFlush(_display);
        }
        if ((features & WindowFeatures.Bottommost) > 0)
        {
            ChangeWMAtoms(handle, state, XInternAtom(_display, "_NET_WM_STATE_BELOW", true));
            if (state)
            {
                XLowerWindow(_display, handle);
            }
            XFlush(_display);
        }
        if ((features & WindowFeatures.Topmost) > 0)
        {
            ChangeWMAtoms(handle, state, XInternAtom(_display, "_NET_WM_STATE_ABOVE", true));
            if (state)
            {
                XRaiseWindow(_display, handle);
            }
            XFlush(_display);
        }
        if ((features & WindowFeatures.Private) > 0)
        {
            // 这个 X11 暂时实现不了
        }
        if ((features & WindowFeatures.ToolWindow) > 0 && toplevel is Window window)
        {
            X11Properties.SetNetWmWindowType(window, state ? X11NetWmWindowType.Utility : X11NetWmWindowType.Normal);
        }
        if ((features & WindowFeatures.SkipManagement) > 0)
        {
            var attributesOld = new XWindowAttributes();
            XGetWindowAttributes(_display, handle, ref attributesOld);
            var b = state ? 1 : 0;
            if (attributesOld.override_redirect != b)
            {
                var attributes = new XSetWindowAttributes
                {
                    override_redirect = b
                };
                XUnmapWindow(_display, handle);
                XChangeWindowAttributes(_display, handle, CWOverrideRedirect, ref attributes);
                Dispatcher.UIThread.InvokeAsync(() =>
                {
                    XMapWindow(_display, handle);
                    XFlush(_display);
                });
            }
        }
        
    }

    public WindowFeatures GetWindowFeatures(TopLevel topLevel)
    {
        return WindowFeatures.None;
    }

    public void RegisterForegroundWindowChangedEvent(EventHandler<ForegroundWindowChangedEventArgs> handler)
    {
        _handlers.Add(handler);
    }

    public void UnregisterForegroundWindowChangedEvent(EventHandler<ForegroundWindowChangedEventArgs> handler)
    {
        _handlers.Remove(handler);
    }

    public string GetWindowTitle(IntPtr handle)
    {
        XTextProperty textProp;
        var atomNetName = XInternAtom(_display, "_NET_WM_NAME", false);
        if (XGetTextProperty(_display, handle, out textProp, atomNetName) == 0)
        {
            IntPtr atomWmName = XInternAtom(_display, "WM_NAME", false);
            XGetTextProperty(_display, handle, out textProp, atomWmName);
        }
        var title = textProp.value != IntPtr.Zero 
            ? Marshal.PtrToStringAnsi(textProp.value) ?? "" 
            : "";

        return title;
    }

    public string GetWindowClassName(IntPtr handle)
    {
        if (XGetClassHint(_display, handle, out var hint) == 0)
            throw new Exception("无法获取 ClassHint");

        var cls   = Marshal.PtrToStringAnsi(hint.res_class);

        XFree(hint.res_class);

        return cls ?? "";
    }

    public bool IsWindowMaximized(IntPtr handle)
    {
        return XExtensions.GetWindowState(handle) == WindowState.Maximized;
    }

    public bool IsWindowMinimized(IntPtr handle)
    {
        return XExtensions.GetWindowState(handle) == WindowState.Minimized;
    }

    public bool IsForegroundWindowFullscreen(Screen screen)
    {  
        return XExtensions.GetWindowState(ForegroundWindowHandle) == WindowState.FullScreen;
    }

    public bool IsForegroundWindowMaximized(Screen screen)
    {
        return XExtensions.GetWindowState(ForegroundWindowHandle) == WindowState.Maximized;
    }

    public Point GetMousePos()
    {
        var root = _root;

        var success = XQueryPointer(
            _display,
            root,
            out _,
            out _,
            out var rootX,
            out var rootY,
            out _,
            out _,
            out _);

        return new Point(rootX, rootY);
    }

    public IntPtr ForegroundWindowHandle { get; set; }
    public int GetWindowPid(IntPtr handle)
    {
        IntPtr pidAtom       = XInternAtom(_display, "_NET_WM_PID",    false);
        IntPtr cardinalAtom  = XInternAtom(_display, "CARDINAL",       false);
        if (pidAtom == IntPtr.Zero || cardinalAtom == IntPtr.Zero)
            return -1;

        IntPtr actualType;
        int    actualFormat;
        ulong  nItems, bytesAfter;
        IntPtr propPid;

        int status = XGetWindowProperty(
            _display,
            handle,
            pidAtom,
            0,      // long_offset
            1,      // long_length
            false,  // delete
            cardinalAtom,
            out actualType,
            out actualFormat,
            out nItems,
            out bytesAfter,
            out propPid);

        if (status != 0 || propPid == IntPtr.Zero || nItems == 0)
            return 0;

        // 读取第一个（也是唯一一个）32 位整数
        int pid = Marshal.ReadInt32(propPid);
        XFree(propPid);
        return pid;
    }

    public void ClearWindow(TopLevel topLevel)
    {
        var handle = topLevel.TryGetPlatformHandle()?.Handle ?? nint.Zero;
        if (handle == nint.Zero)
        {
            return;
        }

        XClearWindow(_display, handle);
    }
    
    private void ChangeWMAtoms(nint window, bool enable, params IntPtr[] atoms)
    {
        var wmState = X.XInternAtom(_display, "_NET_WM_STATE", true);

        var xev = new XEvent
        {
            ClientMessageEvent =
            {
                type = XEventName.ClientMessage,
                send_event = 1,
                window = window,
                message_type = wmState,
                format = 32,
                ptr1 = new IntPtr(enable ? 1 : 0),
                ptr2 = atoms[0],
                ptr3 = atoms.Length > 1 ? atoms[1] : IntPtr.Zero,
                ptr4 = atoms.Length > 2 ? atoms[2] : IntPtr.Zero
            }
        };
        XSendEvent(_display, _root, false,
            new IntPtr((int)(XEventMask.SubstructureRedirectMask | XEventMask.SubstructureNotifyMask)), ref xev);
    }
}
