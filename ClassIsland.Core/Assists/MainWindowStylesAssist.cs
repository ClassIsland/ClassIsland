using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace ClassIsland.Core.Assists;

/// <summary>
/// 主界面样式助手类，用于传递当前上下文的主界面样式信息。
/// </summary>
public class MainWindowStylesAssist
{
    public static readonly AttachedProperty<bool> IsIslandSeperatedProperty =
        AvaloniaProperty.RegisterAttached<MainWindowStylesAssist, Control, bool>("IsIslandSeperated", inherits:true);

    public static void SetIsIslandSeperated(Control obj, bool value) => obj.SetValue(IsIslandSeperatedProperty, value);
    public static bool GetIsIslandSeperated(Control obj) => obj.GetValue(IsIslandSeperatedProperty);

    public static readonly AttachedProperty<double> CornerRadiusProperty =
        AvaloniaProperty.RegisterAttached<MainWindowStylesAssist, Control, double>("CornerRadius", inherits:true);

    public static void SetCornerRadius(Control obj, double value) => obj.SetValue(CornerRadiusProperty, value);
    public static double GetCornerRadius(Control obj) => obj.GetValue(CornerRadiusProperty);

    public static readonly AttachedProperty<double> IslandSpacingProperty =
        AvaloniaProperty.RegisterAttached<MainWindowStylesAssist, Control, double>("IslandSpacing", inherits:true);

    public static void SetIslandSpacing(Control obj, double value) => obj.SetValue(IslandSpacingProperty, value);
    public static double GetIslandSpacing(Control obj) => obj.GetValue(IslandSpacingProperty);
    

    public static readonly AttachedProperty<bool> IsProgressAccuracyReducedProperty =
        AvaloniaProperty.RegisterAttached<MainWindowStylesAssist, Control, bool>("IsProgressAccuracyReduced", inherits:true);

    public static void SetIsProgressAccuracyReduced(Control obj, bool value) => obj.SetValue(IsProgressAccuracyReducedProperty, value);
    public static bool GetIsProgressAccuracyReduced(Control obj) => obj.GetValue(IsProgressAccuracyReducedProperty);

    public static readonly AttachedProperty<Color> BackgroundCorlorProperty =
        AvaloniaProperty.RegisterAttached<MainWindowStylesAssist, Control, Color>("BackgroundColor", inherits:true);

    public static void SetBackgroundCorlor(Control obj, Color value) => obj.SetValue(BackgroundCorlorProperty, value);
    public static Color GetBackgroundColor(Control obj) => obj.GetValue(BackgroundCorlorProperty);

    public static readonly AttachedProperty<double> BackgroundOpacityProperty =
        AvaloniaProperty.RegisterAttached<MainWindowStylesAssist, Control, double>("BackgroundOpacity", 0.5, inherits: true);

    public static void SetBackgroundOpacity(Control obj, double value) => obj.SetValue(BackgroundOpacityProperty, value);
    public static double GetBackgroundOpacity(Control obj) => obj.GetValue(BackgroundOpacityProperty);

    public static readonly AttachedProperty<bool> IsCustomBackgroundColorEnabledProperty =
        AvaloniaProperty.RegisterAttached<MainWindowStylesAssist, Control, bool>("IsCustomBackgroundColorEnabled", inherits: true);

    public static void SetIsCustomBackgroundColorEnabled(Control obj, bool value) => obj.SetValue(IsCustomBackgroundColorEnabledProperty, value);
    public static bool GetIsCustomBackgroundColorEnabled(Control obj) => obj.GetValue(IsCustomBackgroundColorEnabledProperty);

    public static readonly AttachedProperty<bool> MainWindowInEditModeProperty =
        AvaloniaProperty.RegisterAttached<MainWindowStylesAssist, Control, bool>("MainWindowInEditMode", inherits: true);

    public static void SetMainWindowInEditMode(Control obj, bool value) => obj.SetValue(MainWindowInEditModeProperty, value);
    public static bool GetMainWindowInEditMode(Control obj) => obj.GetValue(MainWindowInEditModeProperty);

    // 以下属性由主窗口设置并通过属性继承向下传递，代替子树内绑定到主窗口的祖先绑定 (RelativeSource AncestorType)。
    // 祖先绑定会为每个绑定的控件创建 VisualLocator 追踪器，布局切换重建控件树时这些追踪器会阻止旧控件被回收 (见 #2080)。
    public static readonly AttachedProperty<int> WindowDockingLocationProperty =
        AvaloniaProperty.RegisterAttached<MainWindowStylesAssist, Control, int>("WindowDockingLocation", inherits: true);

    public static void SetWindowDockingLocation(Control obj, int value) => obj.SetValue(WindowDockingLocationProperty, value);
    public static int GetWindowDockingLocation(Control obj) => obj.GetValue(WindowDockingLocationProperty);

    public static readonly AttachedProperty<string?> LastStoryboardNameProperty =
        AvaloniaProperty.RegisterAttached<MainWindowStylesAssist, Control, string?>("LastStoryboardName", inherits: true);

    public static void SetLastStoryboardName(Control obj, string? value) => obj.SetValue(LastStoryboardNameProperty, value);
    public static string? GetLastStoryboardName(Control obj) => obj.GetValue(LastStoryboardNameProperty);

    public static readonly AttachedProperty<bool> IsOverlayOpenedProperty =
        AvaloniaProperty.RegisterAttached<MainWindowStylesAssist, Control, bool>("IsOverlayOpened", inherits: true);

    public static void SetIsOverlayOpened(Control obj, bool value) => obj.SetValue(IsOverlayOpenedProperty, value);
    public static bool GetIsOverlayOpened(Control obj) => obj.GetValue(IsOverlayOpenedProperty);
}