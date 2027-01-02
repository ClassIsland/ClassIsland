using System;
using System.Collections.Generic;
using System.Linq;
using ClassIsland.Shared.Models.Profile;

namespace ClassIsland.Models.Profile;

/// <summary>
/// 分科预设，按科目名称将档案中的科目归入预设的分组。
/// </summary>
public sealed class SubjectGroupPreset
{
    // 各校、各班开设的外语不同，统称和具体语种都归入同一分组。
    private static readonly string[] ForeignLanguages = ["外语", "英语", "日语", "俄语", "德语", "法语", "西班牙语"];

    private static readonly string[] Minors =
        ["体育", "体育与健康", "音乐", "美术", "信息技术", "信息科技", "计算机", "劳动", "劳动技术", "综合实践"];

    public static SubjectGroupPreset Primary { get; } = new(
        new Section("主科", ["语文", "数学", ..ForeignLanguages]),
        new Section("副科", ["科学", "道德与法治", "道法", "品德与社会", "品德与生活", ..Minors]));

    public static SubjectGroupPreset Middle { get; } = new(
        new Section("主科", ["语文", "数学", ..ForeignLanguages, "物理", "化学"]),
        new Section("副科", Minors),
        new Section("小四门", ["政治", "思想政治", "道德与法治", "道法", "历史", "地理", "生物"]));

    public static SubjectGroupPreset High { get; } = new(
        new Section("必修", ["语文", "数学", ..ForeignLanguages]),
        new Section("副科", Minors),
        new Section("理科", ["物理", "化学", "生物"]),
        new Section("文科", ["政治", "思想政治", "思政", "历史", "地理"]));

    private readonly Section[] _sections;

    private SubjectGroupPreset(params Section[] sections)
    {
        _sections = sections;
    }

    /// <summary>
    /// 用预设替换档案中现有的科目分组。没有匹配到分组的科目将变为未分组。
    /// </summary>
    public void Apply(Shared.Models.Profile.Profile profile)
    {
        // 逐个删除而不用 Clear：Clear 触发的 Reset 事件不携带被移除的项目，绑定到界面的列表无法据此更新。
        foreach (var id in profile.SubjectGroups.Keys.ToList())
        {
            profile.DeleteSubjectGroup(id);
        }

        foreach (var section in _sections)
        {
            var id = Guid.NewGuid();
            profile.SubjectGroups.Add(id, new SubjectGroup
            {
                Name = section.Name
            });
            foreach (var subject in profile.Subjects.Values
                         .Where(x => section.SubjectNames.Contains(x.Name?.Trim() ?? "")))
            {
                subject.GroupId = id;
            }
        }
    }

    private sealed record Section(string Name, string[] SubjectNames);
}
