using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using ClassIsland.Models.Profile;

namespace ClassIsland.Controls;

/// <summary>
/// 科目选择列表的换行面板，可让每个科目分组从新的一行开始。
/// </summary>
public class SubjectSelectionWrapPanel : WrapPanel
{
    public static readonly StyledProperty<bool> IsGroupRowModeProperty =
        AvaloniaProperty.Register<SubjectSelectionWrapPanel, bool>(nameof(IsGroupRowMode));

    /// <summary>
    /// 是否让每个科目分组从新的一行开始。
    /// </summary>
    public bool IsGroupRowMode
    {
        get => GetValue(IsGroupRowModeProperty);
        set => SetValue(IsGroupRowModeProperty, value);
    }

    static SubjectSelectionWrapPanel()
    {
        AffectsMeasure<SubjectSelectionWrapPanel>(IsGroupRowModeProperty);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        if (!IsGroupRowMode)
        {
            return base.MeasureOverride(constraint);
        }

        foreach (var child in Children)
        {
            child.Measure(constraint);
        }

        var width = 0.0;
        var height = 0.0;
        foreach (var line in GetLines(constraint.Width))
        {
            width = Math.Max(width, line.Width);
            height += line.Height;
        }

        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (!IsGroupRowMode)
        {
            return base.ArrangeOverride(finalSize);
        }

        var y = 0.0;
        foreach (var line in GetLines(finalSize.Width))
        {
            var x = 0.0;
            for (var i = line.Start; i < line.End; i++)
            {
                var width = Children[i].DesiredSize.Width;
                Children[i].Arrange(new Rect(x, y, width, line.Height));
                x += width;
            }
            y += line.Height;
        }

        return finalSize;
    }

    private IEnumerable<(int Start, int End, double Width, double Height)> GetLines(double availableWidth)
    {
        var start = 0;
        var width = 0.0;
        var height = 0.0;
        for (var i = 0; i < Children.Count; i++)
        {
            var size = Children[i].DesiredSize;
            // 布局取整会让排列时的宽度与测量时有微小出入，需留出误差，以免多换一行。
            if (i > start && (Children[i].DataContext is SubjectGroupHeaderItem
                              || width + size.Width > availableWidth + LayoutHelper.LayoutEpsilon))
            {
                yield return (start, i, width, height);
                start = i;
                width = 0;
                height = 0;
            }

            width += size.Width;
            height = Math.Max(height, size.Height);
        }

        if (start < Children.Count)
        {
            yield return (start, Children.Count, width, height);
        }
    }
}
