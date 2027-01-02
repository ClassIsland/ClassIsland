using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Text.Json.Serialization;
using ClassIsland.Shared.ComponentModels;
using ClassIsland.Shared.Enums;
using CommunityToolkit.Mvvm.ComponentModel;
using CsesSharp.Models;

namespace ClassIsland.Shared.Models.Profile;

/// <summary>
/// 代表一个存储了课表、时间表和科目等信息的档案。
/// </summary>
public class Profile : ObservableRecipient
{
    private string _name = "";
    private ObservableOrderedDictionary<Guid, TimeLayout> _timeLayouts = new();
    private ObservableOrderedDictionary<Guid, ClassPlan> _classPlans = new();
    private ObservableOrderedDictionary<Guid, Subject> _subjects = new();
    private ObservableOrderedDictionary<Guid, SubjectGroup> _subjectGroups = new();
    private bool _isOverlayClassPlanEnabled = false;
    private Guid? _overlayClassPlanId = null;
    private Guid? _tempClassPlanId;
    private DateTime _tempClassPlanSetupTime = DateTime.Now;
    private ObservableOrderedDictionary<Guid, ClassPlanGroup> _classPlanGroups = new();
    private Guid _selectedClassPlanGroupId = ClassPlanGroup.DefaultGroupGuid;
    private Guid? _tempClassPlanGroupId;
    private DateTime _tempClassPlanGroupExpireTime = DateTime.Now;
    private bool _isTempClassPlanGroupEnabled = false;
    private TempClassPlanGroupType _tempClassPlanGroupType = TempClassPlanGroupType.Inherit;
    private Guid _id = Guid.NewGuid();
    private ObservableOrderedDictionary<DateTime, OrderedSchedule> _orderedSchedules = new();
    private ObservableOrderedDictionary<Guid, ScheduleItem> _scheduleV2Items = new();
    private ScheduleType _scheduleType = ScheduleType.Classic;
    private List<ProfileMigration> _migrations = [];
    private ObservableOrderedDictionary<DateTime, OrderedScheduleV2> _orderedSchedulesV2 = [];

    /// <summary>
    /// 实例化对象
    /// </summary>
    public Profile()
    {
        // 初始化课表群
        if (!ClassPlanGroups.ContainsKey(ClassPlanGroup.DefaultGroupGuid))
        {
            ClassPlanGroups.Add(ClassPlanGroup.DefaultGroupGuid, new()
            {
                Name = "默认"
            });
        }
        if (!ClassPlanGroups.ContainsKey(ClassPlanGroup.GlobalGroupGuid))
        {
            ClassPlanGroups.Add(ClassPlanGroup.GlobalGroupGuid, new()
            {
                Name = "全局课表群",
                IsGlobal = true
            });
        }
    }

    /// <summary>
    /// 重写指定时间表在所有课表中，某个时间点所有对应的课程的科目
    /// </summary>
    /// <param name="timeLayoutId">指定的时间表ID</param>
    /// <param name="timePoint">要覆写的课程对应的时间点</param>
    /// <param name="subjectId">要覆写成的科目ID</param>
    public void OverwriteAllClassPlanSubject(Guid timeLayoutId, TimeLayoutItem timePoint, Guid subjectId)
    {
        foreach (var classPlan in from i in ClassPlans where i.Value.TimeLayoutId == timeLayoutId select i.Value)
        {
            classPlan.RefreshClassesList();
            foreach (var i in from i in classPlan.Classes where i.CurrentTimeLayoutItem == timePoint select i)
            {
                i.SubjectId = subjectId;
            }
        }
    }

    /// <summary>
    /// 解散课表群。解散后课表群内的课表将被移动到默认课表群下。
    /// </summary>
    /// <param name="id">要解散的课表群GUID</param>
    /// <exception cref="ArgumentException">
    /// 当尝试解散全局课表群和默认课表群时抛出此异常。
    /// </exception>
    public void DisbandClassPlanGroup(Guid id)
    {
        if (id == ClassPlanGroup.GlobalGroupGuid || id == ClassPlanGroup.DefaultGroupGuid)
        {
            throw new ArgumentException("不能解散默认课表群和全局课表群。", nameof(id));
        }

        foreach (var i in ClassPlans   
                     .Where(x => x.Value.AssociatedGroup == id))
        {
            i.Value.AssociatedGroup = ClassPlanGroup.DefaultGroupGuid;
        }

        ClassPlanGroups.Remove(id);
    }

    /// <summary>
    /// 删除课表群。删除后课表群内的课表也会被一并删除。
    /// </summary>
    /// <param name="id">要删除的课表群GUID</param>
    public void DeleteClassPlanGroup(Guid id)
    {
        if (id == ClassPlanGroup.GlobalGroupGuid || id == ClassPlanGroup.DefaultGroupGuid)
        {
            throw new ArgumentException("不能解散删除课表群和全局课表群。", nameof(id));
        }

        foreach (var i in ClassPlans
                     .Where(x => x.Value.AssociatedGroup == id))
        {
            ClassPlans.Remove(i.Key);
        }
        ClassPlanGroups.Remove(id);
    }

    /// <summary>
    /// 删除科目分组。删除后分组内的科目将变为未分组。
    /// </summary>
    /// <param name="id">要删除的科目分组GUID</param>
    public void DeleteSubjectGroup(Guid id)
    {
        foreach (var i in Subjects
                     .Where(x => x.Value.GroupId == id))
        {
            i.Value.GroupId = Guid.Empty;
        }

        SubjectGroups.Remove(id);
    }

    internal void NotifyPropertyChanged(string propertyName)
    {
        OnPropertyChanged(propertyName);
    }

    /// <summary>
    /// 档案名称
    /// </summary>
    public string Name
    {
        get => _name;
        set
        {
            if (value == _name) return;
            _name = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 存储的时间表字典，键为GUID
    /// </summary>
    public ObservableOrderedDictionary<Guid, TimeLayout> TimeLayouts
    {
        get => _timeLayouts;
        set
        {
            if (Equals(value, _timeLayouts)) return;
            _timeLayouts = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 存储的课表字典，键为GUID
    /// </summary>
    public ObservableOrderedDictionary<Guid, ClassPlan> ClassPlans
    {
        get => _classPlans;
        set
        {
            if (Equals(value, _classPlans)) return;
            _classPlans = value;
            OnPropertyChanged();
            _classPlans.CollectionChanged += delegate(object? sender, NotifyCollectionChangedEventArgs args)
            {
                RefreshTimeLayouts();
            };

            RefreshTimeLayouts();
        }
    }

    internal void RefreshTimeLayouts()
    {
        foreach (var i in _classPlans)
        {
            i.Value.Subjects = Subjects;
            i.Value.TimeLayouts = TimeLayouts;
            i.Value.ClassPlans = ClassPlans;
        }
    }

    /// <summary>
    /// 存储的科目字典，键为GUID
    /// </summary>
    public ObservableOrderedDictionary<Guid, Subject> Subjects
    {
        get => _subjects;
        set
        {
            if (Equals(value, _subjects)) return;
            _subjects = value;
            OnPropertyChanged();
            RefreshTimeLayouts();
        }
    }

    /// <summary>
    /// 存储的科目分组字典，键为GUID
    /// </summary>
    public ObservableOrderedDictionary<Guid, SubjectGroup> SubjectGroups
    {
        get => _subjectGroups;
        set
        {
            if (Equals(value, _subjectGroups)) return;
            _subjectGroups = value;
            OnPropertyChanged();
        }
    }

    [JsonIgnore]
    [Obsolete("请使用 Subjects。", false)]
    public ObservableCollection<Subject> EditingSubjects { get; set; } = new();

    /// <summary>
    /// 是否启用临时层课表
    /// </summary>
    public bool IsOverlayClassPlanEnabled
    {
        get => _isOverlayClassPlanEnabled;
        set
        {
            if (value == _isOverlayClassPlanEnabled) return;
            _isOverlayClassPlanEnabled = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 临时层课表ID
    /// </summary>
    public Guid? OverlayClassPlanId
    {
        get => _overlayClassPlanId;
        set
        {
            if (value == _overlayClassPlanId) return;
            _overlayClassPlanId = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasOverlayClassPlan));
        }
    }

    /// <summary>
    /// 临时课表ID
    /// </summary>
    public Guid? TempClassPlanId
    {
        get => _tempClassPlanId;
        set
        {
            if (value == _tempClassPlanId) return;
            _tempClassPlanId = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 临时课表设置时间
    /// </summary>
    public DateTime TempClassPlanSetupTime
    {
        get => _tempClassPlanSetupTime;
        set
        {
            if (value.Equals(_tempClassPlanSetupTime)) return;
            _tempClassPlanSetupTime = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 该档案包含的课表群。
    /// </summary>
    public ObservableOrderedDictionary<Guid, ClassPlanGroup> ClassPlanGroups
    {
        get => _classPlanGroups;
        set
        {
            if (Equals(value, _classPlanGroups)) return;
            _classPlanGroups = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 当前选中的课表群GUID。
    /// </summary>
    public Guid SelectedClassPlanGroupId
    {
        get => _selectedClassPlanGroupId;
        set
        {
            if (value == _selectedClassPlanGroupId) return;
            _selectedClassPlanGroupId = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 当前选中的临时课表群ID。
    /// </summary>
    public Guid? TempClassPlanGroupId
    {
        get => _tempClassPlanGroupId;
        set
        {
            if (value == _tempClassPlanGroupId) return;
            _tempClassPlanGroupId = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 当前选中的临时课表群失效时间。
    /// </summary>
    public DateTime TempClassPlanGroupExpireTime
    {
        get => _tempClassPlanGroupExpireTime;
        set
        {
            if (value.Equals(_tempClassPlanGroupExpireTime)) return;
            _tempClassPlanGroupExpireTime = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 是否启用临时课表群。
    /// </summary>
    public bool IsTempClassPlanGroupEnabled
    {
        get => _isTempClassPlanGroupEnabled;
        set
        {
            if (value == _isTempClassPlanGroupEnabled) return;
            _isTempClassPlanGroupEnabled = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 临时课表群类型。
    /// </summary>
    public TempClassPlanGroupType TempClassPlanGroupType
    {
        get => _tempClassPlanGroupType;
        set
        {
            if (value == _tempClassPlanGroupType) return;
            _tempClassPlanGroupType = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 档案 ID
    /// </summary>
    public Guid Id
    {
        get => _id;
        set
        {
            if (value == _id) return;
            _id = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 已预定启用的课表
    /// </summary>
    public ObservableOrderedDictionary<DateTime, OrderedSchedule> OrderedSchedules
    {
        get => _orderedSchedules;
        set
        {
            if (Equals(value, _orderedSchedules)) return;
            _orderedSchedules = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 课程安排
    /// </summary>
    public ObservableOrderedDictionary<Guid, ScheduleItem> ScheduleItems
    {
        get => _scheduleV2Items;
        set
        {
            if (Equals(value, _scheduleV2Items)) return;
            _scheduleV2Items = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 课程模式
    /// </summary>
    public ScheduleType ScheduleType
    {
        get => _scheduleType;
        set
        {
            if (value == _scheduleType) return;
            _scheduleType = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 档案已应用的迁移。
    /// </summary>
    public List<ProfileMigration> Migrations
    {
        get => _migrations;
        set
        {
            if (Equals(value, _migrations)) return;
            _migrations = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 已预定的启用日程
    /// </summary>
    public ObservableOrderedDictionary<DateTime, OrderedScheduleV2> OrderedSchedulesV2
    {
        get => _orderedSchedulesV2;
        set
        {
            if (Equals(value, _orderedSchedulesV2)) return;
            _orderedSchedulesV2 = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 是否启用临时层课表
    /// </summary>
    [JsonIgnore]
    public bool HasOverlayClassPlan => OverlayClassPlanId != null;
}
