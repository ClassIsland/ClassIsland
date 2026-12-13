using System;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Avalonia.Rendering;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Helpers.Native;
using ClassIsland.Platforms.Abstraction;
using ClassIsland.Platforms.Abstraction.Enums;
using ClassIsland.Shared.Interfaces.Controls;
using ClassIsland.Services;
using ClassIsland.ViewModels;

using Microsoft.Extensions.Logging;
using Control = Avalonia.Controls.Control;

namespace ClassIsland.Views;

/// <summary>
/// TopmostEffectWindow.xaml 的交互逻辑
/// </summary>
public partial class TopmostEffectWindow : Window, ITopmostEffectPlayer
{
    public TopmostEffectWindowViewModel ViewModel { get; } = new();

    public bool IsShowed { get; set; } = false;

    /// <summary>
    /// 特效窗口当前的层级。窗口句柄尚未创建时先缓存该状态，显示时再应用。
    /// </summary>
    private bool _isTopmostLayer = true;

    /// <summary>
    /// 特效窗口被（重新）置底时触发。置底会把特效窗口排到主界面下方，主界面需要借此重新置底，
    /// 以使特效保持在主界面上方。
    /// </summary>
    public event EventHandler? BottommostApplied;

    private ILogger<TopmostEffectWindow> Logger { get; }

    public SettingsService SettingsService { get; }

    public TopmostEffectWindow(ILogger<TopmostEffectWindow> logger, SettingsService settingsService)
    {
        Logger = logger;
        SettingsService = settingsService;
        InitializeComponent();
        DataContext = this;
        ViewModel.EffectControls.CollectionChanged += EffectControlsOnCollectionChanged;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
#if DEBUG
        // RendererDiagnostics.DebugOverlays = RendererDebugOverlays.Fps;
#endif
    }

    private void EffectControlsOnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        Logger.LogDebug("EffectControls.Count = {}", ViewModel.EffectControls.Count);
        if (ViewModel.EffectControls.Count > 0)
        {
            if (IsShowed) return;
            Show();
            IsShowed = true;
            Logger.LogDebug("显示顶层效果窗口。");
        }
        else
        {
            if (!IsShowed) return;
            Hide();
            IsShowed = false;
            Logger.LogDebug("隐藏顶层效果窗口。");
        }
    }

    public void PlayEffect(INotificationEffectControl effect)
    {
        Logger.LogInformation("播放顶层特效：{}", effect);
        if (effect is not Control element)
            return;
        if (ViewModel.IsEditMode)
        {
            Logger.LogInformation("由于应用处于编辑模式，将丢弃当前顶层特效");
            return;
        }
        ViewModel.EffectControls.Add(element);
        if (!element.IsLoaded)
        {
            element.Loaded += (sender, args) => SetupEffectVisual(element, effect);
        }
        else
        {
            SetupEffectVisual(element, effect);
        }
    }

    private void SetupEffectVisual(Control visual1, INotificationEffectControl effect)
    {
        effect.EffectCompleted += (sender, args) =>
        {
            Logger.LogInformation("结束播放并移除顶层特效：{}", effect);
            ViewModel.EffectControls.Remove(visual1);
        };
        effect.Play();
    }

    public void UpdateWindowPos(Screen screen, double scale, bool fullscreen)
    {
        //if (!IsShowed)
        //    return;
        var bounds = fullscreen ? screen.Bounds : screen.WorkingArea;
        Width = bounds.Width * scale - (fullscreen ? 1 : 0) ;  // 防止因全屏导致的奇奇怪怪的问题
        Height = bounds.Height * scale;
        Position = new PixelPoint(bounds.X, bounds.Y);
        // Logger.LogTrace("Updated Window Pos: w:{} h:{} x:{} y:{}", Width, Height, Position.X, Position.Y);
    }

    private void TopmostEffectWindow_OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (e.CloseReason is WindowCloseReason.OSShutdown or WindowCloseReason.ApplicationShutdown)
        {
            return;
        }
        e.Cancel = true;
    }

    /// <summary>
    /// 将特效窗口设置到与主界面相同的窗口层级。
    /// </summary>
    /// <param name="topmost">主界面当前是否置顶</param>
    public void UpdateWindowLayer(bool topmost)
    {
        _isTopmostLayer = topmost;
        ApplyWindowLayer();
    }

    private void ApplyWindowLayer()
    {
        var features = WindowFeatures.Transparent | WindowFeatures.ToolWindow;
        Topmost = _isTopmostLayer;
        if (_isTopmostLayer)
        {
            features |= WindowFeatures.Topmost | WindowFeatures.SkipManagement;
        }
        else
        {
            features |= WindowFeatures.Bottommost;
        }
        PlatformServices.WindowPlatformService.SetWindowFeature(this, features, true);
        if (_isTopmostLayer)
        {
            return;
        }
        // 置底状态由窗口管理器维护，置底时不能跳过窗口管理器
        PlatformServices.WindowPlatformService.SetWindowFeature(this, WindowFeatures.SkipManagement, false);
        BottommostApplied?.Invoke(this, EventArgs.Empty);
    }

    public override void Show()
    {
        ShowActivated = false;
        ShowInTaskbar = false;
        Topmost = _isTopmostLayer;
        base.Show();
        ApplyWindowLayer();
    }

    private void Control_OnLoaded(object? sender, RoutedEventArgs e)
    {
        
    }
}

