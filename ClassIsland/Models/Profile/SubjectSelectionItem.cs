using System;
using ClassIsland.Shared.Models.Profile;

namespace ClassIsland.Models.Profile;

/// <summary>
/// 科目选择器中的一个科目。
/// </summary>
public sealed class SubjectSelectionItem(Guid key, Subject value)
{
    public Guid Key { get; } = key;

    public Subject Value { get; } = value;

    /// <summary>
    /// 返回科目名，供下拉框按键搜索时匹配。
    /// </summary>
    public override string ToString() => Value.Name;
}
