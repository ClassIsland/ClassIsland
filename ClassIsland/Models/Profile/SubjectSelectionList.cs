using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using ClassIsland.Shared.ComponentModels;
using ClassIsland.Shared.Models.Profile;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ClassIsland.Models.Profile;

/// <summary>
/// 供科目选择器绑定的科目列表。科目按档案中的分组排列，每组前带有分组标题，并随档案变化自动更新。
/// </summary>
public sealed class SubjectSelectionList : ObservableObject, IDisposable
{
    private readonly ObservableOrderedDictionary<Guid, Subject> _subjects;
    private readonly ObservableOrderedDictionary<Guid, SubjectGroup> _subjectGroups;
    private readonly SubjectSelectionItem? _defaultItem;
    private readonly SubjectGroupHeaderItem _ungroupedHeader = new(SubjectGroup.Ungrouped);
    private readonly HashSet<Subject> _observedSubjects = [];
    private IReadOnlyList<object> _items = [];
    private bool _isDisposed;

    /// <summary>
    /// 选择器的数据源，由 <see cref="SubjectSelectionItem"/> 和 <see cref="SubjectGroupHeaderItem"/> 组成。
    /// </summary>
    public IReadOnlyList<object> Items
    {
        get => _items;
        private set => SetProperty(ref _items, value);
    }

    /// <summary>
    /// 初始化一个 <see cref="SubjectSelectionList"/> 对象。
    /// </summary>
    /// <param name="profile">科目所在的档案</param>
    /// <param name="defaultSubject">排在最前面、代表 <see cref="Guid.Empty"/> 的选项，为空时不添加</param>
    public SubjectSelectionList(Shared.Models.Profile.Profile profile, Subject? defaultSubject = null)
    {
        _subjects = profile.Subjects;
        _subjectGroups = profile.SubjectGroups;
        _defaultItem = defaultSubject == null ? null : new SubjectSelectionItem(Guid.Empty, defaultSubject);

        _subjects.CollectionChanged += ProfileOnCollectionChanged;
        _subjectGroups.CollectionChanged += ProfileOnCollectionChanged;
        Refresh();
    }

    private void ProfileOnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => Refresh();

    private void SubjectOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Subject.GroupId))
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        ObserveSubjects();

        // 未变化的条目沿用原对象，这样列表内容没有变化时就不必更换数据源。
        var existingItems = Items.OfType<SubjectSelectionItem>()
            .ToLookup(x => (x.Key, x.Value));
        var existingHeaders = Items.OfType<SubjectGroupHeaderItem>()
            .ToLookup(x => x.Group);
        var subjectsByGroup = _subjects.ToLookup(
            x => _subjectGroups.ContainsKey(x.Value.GroupId) ? x.Value.GroupId : Guid.Empty,
            x => existingItems[(x.Key, x.Value)].FirstOrDefault() ?? new SubjectSelectionItem(x.Key, x.Value));

        var items = new List<object>();
        if (_defaultItem != null)
        {
            items.Add(_defaultItem);
        }
        foreach (var (id, group) in _subjectGroups)
        {
            items.Add(existingHeaders[group].FirstOrDefault() ?? new SubjectGroupHeaderItem(group));
            items.AddRange(subjectsByGroup[id]);
        }
        if (_subjectGroups.Count > 0 && subjectsByGroup.Contains(Guid.Empty))
        {
            items.Add(_ungroupedHeader);
        }
        items.AddRange(subjectsByGroup[Guid.Empty]);

        if (!items.SequenceEqual(Items))
        {
            Items = items;
        }
    }

    private void ObserveSubjects()
    {
        // Reset 事件不携带被移除的科目，因此按当前内容比对，而不依赖事件参数。
        var subjects = _subjects.Values.ToHashSet();
        foreach (var subject in _observedSubjects.Except(subjects).ToList())
        {
            subject.PropertyChanged -= SubjectOnPropertyChanged;
            _observedSubjects.Remove(subject);
        }
        foreach (var subject in subjects.Where(x => _observedSubjects.Add(x)))
        {
            subject.PropertyChanged += SubjectOnPropertyChanged;
        }
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _subjects.CollectionChanged -= ProfileOnCollectionChanged;
        _subjectGroups.CollectionChanged -= ProfileOnCollectionChanged;
        foreach (var subject in _observedSubjects)
        {
            subject.PropertyChanged -= SubjectOnPropertyChanged;
        }
        _observedSubjects.Clear();
    }
}
