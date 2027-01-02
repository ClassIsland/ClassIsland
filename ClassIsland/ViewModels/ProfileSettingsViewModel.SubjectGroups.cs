using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using Avalonia.Threading;
using ClassIsland.Core.ComponentModels;
using ClassIsland.Models.Profile;
using ClassIsland.Shared.Models.Profile;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ClassIsland.ViewModels;

public partial class ProfileSettingsViewModel
{
    /// <summary>
    /// 代表筛选“全部”科目。仅用于界面，不会写入档案。
    /// </summary>
    public static Guid AllSubjectGroupId { get; } = new("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF");

    private static readonly KeyValuePair<Guid, SubjectGroup> AllSubjectGroupFilter =
        new(AllSubjectGroupId, new SubjectGroup { Name = "全部" });

    private bool _isSubjectGroupingRefreshPending;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedSubjectGroup))]
    private Guid _selectedSubjectGroupId = AllSubjectGroupId;

    /// <summary>
    /// 当前筛选的分组。筛选“全部”或“未分组”时为 null。
    /// </summary>
    public SubjectGroup? SelectedSubjectGroup =>
        ProfileService.Profile.SubjectGroups.GetValueOrDefault(SelectedSubjectGroupId);

    public SyncDictionaryList<Guid, SubjectGroup> SubjectGroups { get; }

    public SubjectSelectionList SubjectSelections { get; }

    public SubjectSelectionList ScheduleItemSubjectSelections { get; }

    public ObservableCollection<KeyValuePair<Guid, SubjectGroup>> SubjectGroupFilters { get; } = [];

    public ObservableCollection<KeyValuePair<Guid, Subject>> FilteredSubjects { get; } = [];

    private void InitializeSubjectGroups()
    {
        SubjectGroups.List.CollectionChanged += (_, _) => RefreshSubjectGroupFilters();
        Subjects.List.CollectionChanged += (_, _) => RefreshFilteredSubjects();
        SubjectSelections.PropertyChanged += SubjectSelectionsOnPropertyChanged;
        RefreshSubjectGroupFilters();
        RefreshFilteredSubjects();
    }

    private void SubjectSelectionsOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_isSubjectGroupingRefreshPending)
        {
            return;
        }

        // 分组可能正由表格内的下拉框修改，等它处理完这次选择后再增删表格行，以免重入。
        _isSubjectGroupingRefreshPending = true;
        Dispatcher.UIThread.Post(() =>
        {
            _isSubjectGroupingRefreshPending = false;
            if (_resourcesReleased)
            {
                return;
            }

            // 选中的科目换到其他分组时，让筛选跟随它，否则它会从表格中消失，编辑随之中断。
            if (SelectedSubjectGroupId != AllSubjectGroupId && SelectedSubject != null)
            {
                SelectedSubjectGroupId = GetSubjectGroupId(SelectedSubject);
            }
            RefreshFilteredSubjects();
        });
    }

    partial void OnSelectedSubjectGroupIdChanged(Guid value)
    {
        RefreshFilteredSubjects();
    }

    private void RefreshSubjectGroupFilters()
    {
        List<KeyValuePair<Guid, SubjectGroup>> filters = [AllSubjectGroupFilter, ..SubjectGroups.List];
        // 需要在移除选项前改选，否则分组列表会自行选中相邻的分组。
        if (filters.All(x => x.Key != SelectedSubjectGroupId))
        {
            SelectedSubjectGroupId = AllSubjectGroupId;
        }
        Synchronize(SubjectGroupFilters, filters);
    }

    private void RefreshFilteredSubjects()
    {
        var subjects = Subjects.List
            .Where(x => SelectedSubjectGroupId == AllSubjectGroupId || GetSubjectGroupId(x.Value) == SelectedSubjectGroupId)
            .ToList();
        // 移除选中的行时，表格会改选相邻的行，因此需要提前取消选择，并在移动科目后恢复选择。
        if (SelectedSubjectKvp is { } subject && !subjects.Contains(subject))
        {
            SelectedSubjectKvp = null;
        }
        var selectedSubject = SelectedSubjectKvp;
        Synchronize(FilteredSubjects, subjects);
        SelectedSubjectKvp = selectedSubject;
    }

    private Guid GetSubjectGroupId(Subject subject) =>
        ProfileService.Profile.SubjectGroups.ContainsKey(subject.GroupId) ? subject.GroupId : Guid.Empty;

    private static void Synchronize<T>(ObservableCollection<T> list, List<T> items)
    {
        foreach (var item in list.Except(items).ToList())
        {
            list.Remove(item);
        }

        for (var i = 0; i < items.Count; i++)
        {
            if (i < list.Count && Equals(list[i], items[i]))
            {
                continue;
            }

            // DataGrid 会忽略 Move 事件，因此改变顺序时先移除再插入。
            list.Remove(items[i]);
            list.Insert(i, items[i]);
        }
    }
}
