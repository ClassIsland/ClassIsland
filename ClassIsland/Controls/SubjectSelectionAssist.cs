using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;

namespace ClassIsland.Controls;

/// <summary>
/// 科目选择器的辅助属性。
/// </summary>
public class SubjectSelectionAssist
{
    /// <summary>
    /// 更换数据源后，是否按绑定的 <see cref="SelectingItemsControl.SelectedValue"/> 重新选中条目。
    /// </summary>
    public static readonly AttachedProperty<bool> RestoreSelectionProperty =
        AvaloniaProperty.RegisterAttached<SubjectSelectionAssist, SelectingItemsControl, bool>("RestoreSelection");

    /// <inheritdoc cref="RestoreSelectionProperty"/>
    public static bool GetRestoreSelection(SelectingItemsControl control) => control.GetValue(RestoreSelectionProperty);

    /// <inheritdoc cref="RestoreSelectionProperty"/>
    public static void SetRestoreSelection(SelectingItemsControl control, bool value) => control.SetValue(RestoreSelectionProperty, value);

    static SubjectSelectionAssist()
    {
        // 选中项由绑定的 SelectedValue 初始化后，更换数据源会使 Avalonia 丢失选中项，选择器会显示为空。
        ItemsControl.ItemsSourceProperty.Changed.AddClassHandler<SelectingItemsControl>((control, _) =>
        {
            if (GetRestoreSelection(control) && control.ItemsSource != null)
            {
                BindingOperations.GetBindingExpressionBase(control, SelectingItemsControl.SelectedValueProperty)?.UpdateTarget();
            }
        });
    }
}
