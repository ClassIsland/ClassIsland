using System;
using Avalonia;
using Avalonia.Input;
using ClassIsland.Shared.Models.Profile;

namespace ClassIsland.Models.Profile;

/// <summary>
/// 科目选择器中的分组标题，仅用于展示，不可选中。
/// </summary>
public sealed class SubjectGroupHeaderItem(SubjectGroup group) : AvaloniaObject
{
    static SubjectGroupHeaderItem()
    {
        // 下拉框展开前没有条目容器，ComboBox 只能从条目自身得知它不可选，
        // 否则用方向键或滚轮切换科目时会选中分组标题。
        InputElement.IsEnabledProperty.OverrideDefaultValue<SubjectGroupHeaderItem>(false);
    }

    /// <summary>
    /// 始终为空，使分组标题不会与任何科目 ID 匹配，也不会被写入课程信息。
    /// </summary>
    public Guid? Key => null;

    public SubjectGroup Group { get; } = group;

    public bool IsUngrouped => ReferenceEquals(Group, SubjectGroup.Ungrouped);

    /// <summary>
    /// 返回空文本，避免下拉框按键搜索时匹配到分组标题。
    /// </summary>
    public override string ToString() => "";
}
