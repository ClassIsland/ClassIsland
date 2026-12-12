using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Extensions;
using ClassIsland.Models;
using ClassIsland.Models.Rules;
using ClassIsland.Shared.ComponentModels;
using ClassIsland.Shared.Enums;
using ClassIsland.Shared.IPC;
using ClassIsland.Shared.IPC.Abstractions.Services;
using ClassIsland.Shared.Models.Profile;
using CommunityToolkit.Mvvm.ComponentModel;
using dotnetCampus.Ipc.CompilerServices.GeneratedProxies;
using Microsoft.Extensions.Logging;

namespace ClassIsland.Services;

public class LessonsService : ObservableRecipient, ILessonsService
{
    private DispatcherTimer MainTimer
    {
        get;
    } = new(DispatcherPriority.Render)
    {
        Interval = TimeSpan.FromMilliseconds(50)
    };

    public event EventHandler? PreMainTimerTicked;
    public event EventHandler? PostMainTimerTicked;
    public bool IsTimerRunning => MainTimer.IsEnabled;

    public ClassPlan? CurrentClassPlan
    {
        get;
        set => SetProperty(ref field, value);
    }

    public int CurrentSelectedIndex
    {
        get;
        set => SetProperty(ref field, value);
    } = -1;

    public Subject NextClassSubject
    {
        get;
        set => SetProperty(ref field, value);
    } = Subject.Fallback;

    //public TimeLayoutItem NextTimeLayoutItem
    //{
    //    get => _nextTimeLayoutItem;
    //    set => SetProperty(ref _nextTimeLayoutItem, value);
    //}

    public TimeLayoutItem NextBreakingTimeLayoutItem
    {
        get;
        set => SetProperty(ref field, value);
    } = TimeLayoutItem.Empty;

    public TimeLayoutItem NextClassTimeLayoutItem
    {
        get;
        set => SetProperty(ref field, value);
    } = TimeLayoutItem.Empty;

    public TimeSpan OnClassLeftTime
    {
        get;
        set => SetProperty(ref field, value);
    } = TimeSpan.Zero;

    public TimeState CurrentState
    {
        get;
        set => SetProperty(ref field, value);
    } = TimeState.None;

    public TimeState CurrentOverlayStatus
    {
        get;
        set => SetProperty(ref field, value);
    } = TimeState.None;

    public TimeLayoutItem CurrentTimeLayoutItem
    {
        get;
        set => SetProperty(ref field, value);
    } = TimeLayoutItem.Empty;

    public Subject? CurrentSubject
    {
        get;
        set => SetProperty(ref field, value);
    }

    public ClassInfo? CurrentClassInfo
    {
        get;
        set => SetProperty(ref field, value);
    }

    public ClassInfo? NextClassInfo
    {
        get;
        set => SetProperty(ref field, value);
    }

    public bool IsClassPlanEnabled
    {
        get;
        set => SetProperty(ref field, value);
    } = true;

    public bool IsClassPlanLoaded
    {
        get;
        set => SetProperty(ref field, value);
    } = false;

    public bool IsLessonConfirmed
    {
        get;
        set => SetProperty(ref field, value);
    } = false;

    public TimeSpan OnBreakingTimeLeftTime
    {
        get;
        set => SetProperty(ref field, value);
    } = TimeSpan.Zero;

    public Dictionary<DateOnly, WeakReference<ClassPlan>> ConvertedScheduleItemsCache { get; } = new();

    public HashSet<DateOnly> DirtyScheduleItemDates { get; } = [];

    private readonly Dictionary<Guid, ScheduleItemSubscription> _scheduleItemSubscriptions = new();
    private readonly SerialDisposable _scheduleProfileSubscription = new();
    private readonly IDisposable? _scheduleProfileServiceSubscription;
    private IDisposable? _scheduleItemsCollectionSubscription;
    private readonly CompositeDisposable _orderedScheduleSubscriptions = new();

    private sealed class ScheduleItemSubscription(ScheduleItem item, TimeRule ruleSnapshot) : IDisposable
    {
        public ScheduleItem Item { get; } = item;
        public TimeRule RuleSnapshot { get; set; } = ruleSnapshot;
        public ScheduleItemReplacementTarget? ReplacementTargetSnapshot { get; set; }
        public TimeRule? ObservedRule { get; set; }
        public ObservableCollection<DateOnly>? ObservedEnableDates { get; set; }
        public ObservableCollection<DateOnly>? ObservedExcludedDates { get; set; }
        public ObservableCollection<DateOnly>? ObservedAdditionalDates { get; set; }
        public IDisposable? ItemPropertySubscription { get; set; }
        public IDisposable? RulePropertySubscription { get; set; }
        public IDisposable? EnableDatesCollectionSubscription { get; set; }
        public IDisposable? ExcludedDatesCollectionSubscription { get; set; }
        public IDisposable? AdditionalDatesCollectionSubscription { get; set; }

        public void Dispose()
        {
            ItemPropertySubscription?.Dispose();
            RulePropertySubscription?.Dispose();
            EnableDatesCollectionSubscription?.Dispose();
            ExcludedDatesCollectionSubscription?.Dispose();
            AdditionalDatesCollectionSubscription?.Dispose();
        }
    }

    private static TimeRule CreateTimeRuleSnapshot(TimeRule rule)
    {
        return new TimeRule
        {
            Type = rule.Type,
            RestrictsEnableRange = rule.RestrictsEnableRange,
            RangeEnd = rule.RangeEnd,
            RangeStart = rule.RangeStart,
            WeekDay = rule.WeekDay,
            WeekCountDiv = rule.WeekCountDiv,
            WeekCountDivTotal = rule.WeekCountDivTotal,
            EnableDates = new ObservableCollection<DateOnly>(rule.EnableDates),
            ExcludedDates = new ObservableCollection<DateOnly>(rule.ExcludedDates),
            AdditionalDates = new ObservableCollection<DateOnly>(rule.AdditionalDates),
            LoopCycleDays = rule.LoopCycleDays,
            LoopOffsetDays = rule.LoopOffsetDays
        };
    }

    private void ObserveScheduleProfile()
    {
        var profile = Profile;
        _scheduleProfileSubscription.Disposable = Observable
            .FromEventPattern<PropertyChangedEventHandler, PropertyChangedEventArgs>(
                handler => profile.PropertyChanged += handler,
                handler => profile.PropertyChanged -= handler)
            .Where(x => x.EventArgs.PropertyName is nameof(Profile.ScheduleType) or nameof(Profile.ScheduleItems)
                or nameof(Profile.OrderedSchedulesV2))
            .Subscribe(_ => UpdateScheduleModeSubscriptions());
        UpdateScheduleModeSubscriptions();
    }

    private void UpdateScheduleModeSubscriptions()
    {
        ReleaseScheduleItemSubscriptions();

        var scheduleItems = Profile.ScheduleItems;
        foreach (var (id, scheduleItem) in scheduleItems)
        {
            SubscribeScheduleItem(id, scheduleItem);
        }

        _scheduleItemsCollectionSubscription = Observable
            .FromEventPattern<NotifyCollectionChangedEventHandler, NotifyCollectionChangedEventArgs>(
                handler => scheduleItems.CollectionChanged += handler,
                handler => scheduleItems.CollectionChanged -= handler)
            .Subscribe(x => OnScheduleItemsCollectionChanged(x.EventArgs));

        UpdateOrderedScheduleSubscriptions();
    }

    private void UpdateOrderedScheduleSubscriptions()
    {
        _orderedScheduleSubscriptions.Clear();
        var schedules = Profile.OrderedSchedulesV2;
        _orderedScheduleSubscriptions.Add(Observable
            .FromEventPattern<NotifyCollectionChangedEventHandler, NotifyCollectionChangedEventArgs>(
                handler => schedules.CollectionChanged += handler,
                handler => schedules.CollectionChanged -= handler)
            .Subscribe(_ => UpdateOrderedScheduleSubscriptions()));
        foreach (var schedule in schedules.Values.Distinct())
        {
            _orderedScheduleSubscriptions.Add(Observable
                .FromEventPattern<PropertyChangedEventHandler, PropertyChangedEventArgs>(
                    handler => schedule.PropertyChanged += handler,
                    handler => schedule.PropertyChanged -= handler)
                .Subscribe(_ => InvalidateAllScheduleItemDates()));
        }
        InvalidateAllScheduleItemDates();
    }

    private void ReleaseScheduleItemSubscriptions()
    {
        _orderedScheduleSubscriptions.Clear();
        _scheduleItemsCollectionSubscription?.Dispose();
        _scheduleItemsCollectionSubscription = null;
        foreach (var subscription in _scheduleItemSubscriptions.Values)
        {
            subscription.Dispose();
        }
        _scheduleItemSubscriptions.Clear();
    }

    private void SubscribeScheduleItem(Guid id, ScheduleItem scheduleItem)
    {
        if (_scheduleItemSubscriptions.Remove(id, out var oldSubscription))
        {
            oldSubscription.Dispose();
        }

        var subscription = new ScheduleItemSubscription(
            scheduleItem,
            CreateTimeRuleSnapshot(scheduleItem.EnableRule))
        {
            ReplacementTargetSnapshot = scheduleItem.ReplacementTarget
        };
        _scheduleItemSubscriptions.Add(id, subscription);
        subscription.ItemPropertySubscription = Observable
            .FromEventPattern<PropertyChangedEventHandler, PropertyChangedEventArgs>(
                handler => scheduleItem.PropertyChanged += handler,
                handler => scheduleItem.PropertyChanged -= handler)
            .Subscribe(_ => OnScheduleItemChanged(subscription));
        ResetScheduleItemRuleSubscriptions(subscription);
    }

    private void UnsubscribeScheduleItem(Guid id)
    {
        if (_scheduleItemSubscriptions.Remove(id, out var subscription))
        {
            subscription.Dispose();
        }
    }

    private void ResetScheduleItemRuleSubscriptions(ScheduleItemSubscription subscription)
    {
        subscription.RulePropertySubscription?.Dispose();

        var rule = subscription.Item.EnableRule;
        subscription.ObservedRule = rule;
        subscription.RulePropertySubscription = Observable
            .FromEventPattern<PropertyChangedEventHandler, PropertyChangedEventArgs>(
                handler => rule.PropertyChanged += handler,
                handler => rule.PropertyChanged -= handler)
            .Subscribe(_ => OnScheduleItemChanged(subscription));
        ResetScheduleItemDateSubscriptions(subscription);
    }

    private void ResetScheduleItemDateSubscriptions(ScheduleItemSubscription subscription)
    {
        subscription.EnableDatesCollectionSubscription?.Dispose();
        subscription.ExcludedDatesCollectionSubscription?.Dispose();
        subscription.AdditionalDatesCollectionSubscription?.Dispose();

        var enableDates = subscription.Item.EnableRule.EnableDates;
        subscription.ObservedEnableDates = enableDates;
        subscription.EnableDatesCollectionSubscription = Observable
            .FromEventPattern<NotifyCollectionChangedEventHandler, NotifyCollectionChangedEventArgs>(
                handler => enableDates.CollectionChanged += handler,
                handler => enableDates.CollectionChanged -= handler)
            .Subscribe(_ => OnScheduleItemChanged(subscription));

        var excludedDates = subscription.Item.EnableRule.ExcludedDates;
        subscription.ObservedExcludedDates = excludedDates;
        subscription.ExcludedDatesCollectionSubscription = Observable
            .FromEventPattern<NotifyCollectionChangedEventHandler, NotifyCollectionChangedEventArgs>(
                handler => excludedDates.CollectionChanged += handler,
                handler => excludedDates.CollectionChanged -= handler)
            .Subscribe(_ => OnScheduleItemChanged(subscription));

        var additionalDates = subscription.Item.EnableRule.AdditionalDates;
        subscription.ObservedAdditionalDates = additionalDates;
        subscription.AdditionalDatesCollectionSubscription = Observable
            .FromEventPattern<NotifyCollectionChangedEventHandler, NotifyCollectionChangedEventArgs>(
                handler => additionalDates.CollectionChanged += handler,
                handler => additionalDates.CollectionChanged -= handler)
            .Subscribe(_ => OnScheduleItemChanged(subscription));
    }

    private void OnScheduleItemChanged(ScheduleItemSubscription subscription)
    {
        var replacementTarget = subscription.Item.ReplacementTarget;
        InvalidateScheduleItemDates([subscription.RuleSnapshot, subscription.Item.EnableRule],
            GetReplacementTargetDates(subscription.ReplacementTargetSnapshot?.Date, replacementTarget?.Date));
        subscription.RuleSnapshot = CreateTimeRuleSnapshot(subscription.Item.EnableRule);
        subscription.ReplacementTargetSnapshot = replacementTarget;

        if (!ReferenceEquals(subscription.ObservedRule, subscription.Item.EnableRule))
        {
            ResetScheduleItemRuleSubscriptions(subscription);
        }
        else if (!ReferenceEquals(subscription.ObservedEnableDates, subscription.Item.EnableRule.EnableDates)
                 || !ReferenceEquals(subscription.ObservedExcludedDates, subscription.Item.EnableRule.ExcludedDates)
                 || !ReferenceEquals(subscription.ObservedAdditionalDates, subscription.Item.EnableRule.AdditionalDates))
        {
            ResetScheduleItemDateSubscriptions(subscription);
        }
    }

    private void OnScheduleItemsCollectionChanged(NotifyCollectionChangedEventArgs args)
    {
        if (args.Action == NotifyCollectionChangedAction.Move)
        {
            return;
        }

        var oldItems = args.OldItems?.OfType<KeyValuePair<Guid, ScheduleItem>>().ToList() ?? [];
        var newItems = args.NewItems?.OfType<KeyValuePair<Guid, ScheduleItem>>().ToList() ?? [];
        var affectedRules = new List<TimeRule>();
        var affectedReplacementDates = new HashSet<DateOnly>();

        if (args.Action == NotifyCollectionChangedAction.Reset)
        {
            affectedRules.AddRange(_scheduleItemSubscriptions.Values.Select(x => x.RuleSnapshot));
            affectedRules.AddRange(Profile.ScheduleItems.Values.Select(x => x.EnableRule));
            affectedReplacementDates.UnionWith(_scheduleItemSubscriptions.Values
                .Select(x => x.ReplacementTargetSnapshot?.Date)
                .Where(x => x.HasValue)
                .Select(x => DateOnly.FromDateTime(x!.Value)));
            affectedReplacementDates.UnionWith(Profile.ScheduleItems.Values
                .Select(x => x.ReplacementTarget?.Date)
                .Where(x => x.HasValue)
                .Select(x => DateOnly.FromDateTime(x!.Value)));
        }
        else
        {
            foreach (var (id, scheduleItem) in oldItems)
            {
                affectedRules.Add(_scheduleItemSubscriptions.TryGetValue(id, out var subscription)
                    && ReferenceEquals(subscription.Item, scheduleItem)
                        ? subscription.RuleSnapshot
                        : CreateTimeRuleSnapshot(scheduleItem.EnableRule));
                if (scheduleItem.ReplacementTarget is { } target)
                    affectedReplacementDates.Add(DateOnly.FromDateTime(target.Date));
            }
            affectedRules.AddRange(newItems.Select(x => x.Value.EnableRule));
            foreach (var (_, scheduleItem) in newItems)
            {
                if (scheduleItem.ReplacementTarget is { } target)
                    affectedReplacementDates.Add(DateOnly.FromDateTime(target.Date));
            }
        }

        InvalidateScheduleItemDates(affectedRules, affectedReplacementDates);

        if (args.Action == NotifyCollectionChangedAction.Reset)
        {
            foreach (var subscription in _scheduleItemSubscriptions.Values)
            {
                subscription.Dispose();
            }
            _scheduleItemSubscriptions.Clear();
            foreach (var (id, scheduleItem) in Profile.ScheduleItems)
            {
                SubscribeScheduleItem(id, scheduleItem);
            }
            return;
        }

        foreach (var (id, _) in oldItems)
        {
            UnsubscribeScheduleItem(id);
        }
        foreach (var (id, scheduleItem) in newItems)
        {
            SubscribeScheduleItem(id, scheduleItem);
        }
    }

    private static HashSet<DateOnly> GetReplacementTargetDates(params DateTime?[] dates) =>
        dates.Where(x => x.HasValue)
            .Select(x => DateOnly.FromDateTime(x!.Value))
            .ToHashSet();

    private void InvalidateScheduleItemDates(IEnumerable<TimeRule> rules,
        IEnumerable<DateOnly>? replacementTargetDates = null)
    {
        PruneConvertedScheduleItemsCache();
        var affectedRules = rules.Select(CreateTimeRuleSnapshot).ToList();
        var affectedReplacementDates = replacementTargetDates?.ToHashSet() ?? new HashSet<DateOnly>();
        // An adjusted day depends on its source's original rules, not on the target day's rules.
        Predicate<DateOnly> isDateAffected = date =>
        {
            if (affectedReplacementDates.Contains(date))
            {
                return true;
            }
            if (Profile.OrderedSchedulesV2.TryGetValue(date.ToDateTime(TimeOnly.MinValue), out var schedule))
            {
                if (schedule.SetEmpty) return false;
                date = DateOnly.FromDateTime(schedule.SourceDate);
            }
            return affectedRules.Any(rule => IsTimeRuleSatisfied(rule, date.ToDateTime(TimeOnly.MinValue)));
        };
        foreach (var date in ConvertedScheduleItemsCache.Keys)
        {
            if (isDateAffected(date))
            {
                DirtyScheduleItemDates.Add(date);
            }
        }
        ScheduleItemsInvalidated?.Invoke(this, isDateAffected);
    }

    private void InvalidateAllScheduleItemDates()
    {
        PruneConvertedScheduleItemsCache();
        DirtyScheduleItemDates.UnionWith(ConvertedScheduleItemsCache.Keys);
        ScheduleItemsInvalidated?.Invoke(this, _ => true);
    }

    public OrderedDictionary<Guid, ScheduleItem> GetScheduleItemsByDate(DateOnly date)
    {
        var displayDate = date;
        if (Profile.OrderedSchedulesV2.TryGetValue(date.ToDateTime(TimeOnly.MinValue), out var order))
        {
            if (order.SetEmpty)
            {
                return [];
            }
            date = DateOnly.FromDateTime(order.SourceDate);
        }

        var activeItems = Profile.ScheduleItems
            .Where(x =>
            {
                var ruleDate = x.Value.ReplacementTarget == null ? date : displayDate;
                return IsTimeRuleSatisfied(x.Value.EnableRule, ruleDate.ToDateTime(TimeOnly.MinValue));
            })
            .ToList();
        if (activeItems.Count == 0)
        {
            return [];
        }

        var suppressedIds = Profile.ScheduleItems.Values
            .Where(x => x.ReplacementTarget is { } target &&
                        DateOnly.FromDateTime(target.Date) == displayDate)
            .Select(x => x.ReplacementTarget!.ScheduleItemId)
            .ToHashSet();
        var activeReplacementIds = activeItems
            .Where(x => !suppressedIds.Contains(x.Key) &&
                        x.Value.ReplacementTarget is { } target &&
                        DateOnly.FromDateTime(target.Date) == displayDate)
            .GroupBy(x => x.Value.ReplacementTarget!.ScheduleItemId)
            .ToDictionary(x => x.Key, x => x.Last().Key);

        var items = activeItems
            .Where(x => !suppressedIds.Contains(x.Key))
            .Where(x =>
            {
                if (x.Value.ReplacementTarget is not { } target
                    || DateOnly.FromDateTime(target.Date) != displayDate)
                {
                    return true;
                }
                return activeReplacementIds.TryGetValue(target.ScheduleItemId, out var replacementId)
                       && replacementId == x.Key;
            })
            .OrderBy(x => x.Value.StartTime);
        return new OrderedDictionary<Guid, ScheduleItem>(items);
    }

    private ClassPlan? GetConvertedClassPlanFromScheduleItemsByDate(DateOnly date)
    {
        ClassPlan? classPlan = null;
        if (ConvertedScheduleItemsCache.TryGetValue(date, out var cpRef)
            && cpRef.TryGetTarget(out classPlan)
            && !DirtyScheduleItemDates.Contains(date))
        {
            return classPlan;
        }

        var scheduleItems = 
            GetScheduleItemsByDate(date)
                .ToList();

        if (scheduleItems.Count <= 0)
        {
            DirtyScheduleItemDates.Remove(date);
            ConvertedScheduleItemsCache.Remove(date);
            return null;
        }

        var phonyTimeLayoutId = classPlan?.TimeLayoutId ?? Guid.NewGuid();
        var timeLayout = classPlan?.TimeLayout ?? new TimeLayout()
        {
            Name = date.ToString()
        };
        classPlan ??= new ClassPlan()
        {
            Name = date.ToString(),
            TimeLayouts = new ObservableOrderedDictionary<Guid, TimeLayout>()
            {
                {phonyTimeLayoutId, timeLayout}
            },
            TimeLayoutId = phonyTimeLayoutId
        };
        classPlan.Subjects = Profile.Subjects;

        timeLayout.Layouts.Clear();
        for (var i = 0; i < scheduleItems.Count; i++)
        {
            var (_, item) = scheduleItems[i];
            if (i > 0)
            {
                var (_, prev) = scheduleItems[i - 1];
                timeLayout.Layouts.Add(new TimeLayoutItem()
                {
                    StartTime = prev.EndTime,
                    EndTime = item.StartTime,
                    TimeType = 1
                });
            }
            timeLayout.Layouts.Add(new TimeLayoutItem()
            {
                StartTime = item.StartTime,
                EndTime = item.EndTime,
                TimeType = 0
            });
        }

        classPlan.RefreshClassesList();
        for (int i = 0; i < scheduleItems.Count; i++)
        {
            var (_, item) = scheduleItems[i];
            classPlan.Classes[i].SubjectId = item.SubjectId;
            classPlan.Classes[i].Location = item.Location;
            classPlan.Classes[i].IsEnabled = item.IsEnabled;
        }
        classPlan.MakeValidTimeLayoutItemsDirty();

        DirtyScheduleItemDates.Remove(date);
        ConvertedScheduleItemsCache[date] = new WeakReference<ClassPlan>(classPlan);

        return classPlan;
    }

    private void PruneConvertedScheduleItemsCache()
    {
        var dates = ConvertedScheduleItemsCache
            .Where(x => !x.Value.TryGetTarget(out _))
            .Select(x => x.Key)
            .ToList();

        foreach (var rm in dates)
        {
            ConvertedScheduleItemsCache.Remove(rm);
        }
    }

    public ClassPlan? GetClassPlanByDate(DateTime date) => GetClassPlanByDate(date, out _);

    public ClassPlan? GetClassPlanByDate(DateTime date, out Guid? guid)
    {
        guid = null;
        if (Profile.ScheduleType == ScheduleType.Schedule)
        {
            return GetConvertedClassPlanFromScheduleItemsByDate(DateOnly.FromDateTime(date));
        }

        // 加载临时层（弃用）
        // 现在临时层使用预定临时课表的加载逻辑。
        //if (Profile is { IsOverlayClassPlanEnabled: true, OverlayClassPlanId: not null } &&
        //    Profile.ClassPlans.TryGetValue(Profile.OverlayClassPlanId, out var overlay) &&
        //    overlay.OverlaySetupTime.Date >= date.Date)
        //{
        //    return overlay;
        //}
        // 加载预定的临时课表
        if (Profile.OrderedSchedules.TryGetValue(date.Date, out var orderedScheduleInfo)
            && Profile.ClassPlans.TryGetValue(orderedScheduleInfo.ClassPlanId, out var orderedClassPlan)
            && (!orderedClassPlan.IsOverlay || Profile.IsOverlayClassPlanEnabled))
        {
            guid = orderedScheduleInfo.ClassPlanId;
            return orderedClassPlan;
        }
        // 加载临时课表
        if (Profile.TempClassPlanId != null &&
            Profile.ClassPlans.TryGetValue(Profile.TempClassPlanId ?? Guid.Empty, out var tempClassPlan) &&
            Profile.TempClassPlanSetupTime.Date >= date.Date)
        {
            guid = Profile.TempClassPlanId;
            return tempClassPlan;
        }
        // 加载课表
        var a = Profile.ClassPlans
            .Where(x =>
            {
                var group = x.Value.AssociatedGroup;
                var matchGlobal = group == ClassPlanGroup.GlobalGroupGuid;
                var matchDefault = group == Profile.SelectedClassPlanGroupId;
                if (Profile is not { IsTempClassPlanGroupEnabled: true, TempClassPlanGroupId: not null } 
                    || Profile.TempClassPlanGroupExpireTime.Date < date.Date)
                    return matchDefault || matchGlobal;
                var matchTemp = group == Profile.TempClassPlanGroupId;
                return Profile.TempClassPlanGroupType switch
                {
                    TempClassPlanGroupType.Inherit => matchDefault || matchTemp || matchGlobal,
                    TempClassPlanGroupType.Override => matchTemp || matchGlobal,
                    _ => matchDefault || matchGlobal
                };
            })
            .OrderByDescending(x =>
            {
                var group = x.Value.AssociatedGroup;
                if (group == Profile.TempClassPlanGroupId) return 3;
                if (group == Profile.SelectedClassPlanGroupId) return 2;
                if (group == ClassPlanGroup.GlobalGroupGuid) return 1;
                return 0;
            })
            .Where(p => CheckClassPlan(p.Value, date))
            .Select(p => p);
        var classPlanKvp = a.FirstOrDefault();
        guid = classPlanKvp.Key;
        return classPlanKvp.Value;
    }

    public event EventHandler? OnClass;
    public event EventHandler? OnBreakingTime;
    public event EventHandler? OnAfterSchool;
    public event EventHandler? CurrentTimeStateChanged;
    public event EventHandler<Predicate<DateOnly>>? ScheduleItemsInvalidated;

    public void DebugTriggerOnClass() => OnClass?.Invoke(this, EventArgs.Empty);
    public void DebugTriggerOnBreakingTime() => OnBreakingTime?.Invoke(this, EventArgs.Empty);
    public void DebugTriggerOnAfterSchool() => OnAfterSchool?.Invoke(this, EventArgs.Empty);
    public void DebugTriggerOnStateChanged() => CurrentTimeStateChanged?.Invoke(this, EventArgs.Empty);

    private SettingsService SettingsService { get; }
    private IProfileService ProfileService { get; }
    private ILogger<LessonsService> Logger { get; }
    private IExactTimeService ExactTimeService { get; }
    public IRulesetService RulesetService { get; }
    public IIpcService IpcService { get; }

    private Profile Profile => ProfileService.Profile;
    private Settings Settings => SettingsService.Settings;

    public LessonsService(SettingsService settingsService, IProfileService profileService, ILogger<LessonsService> logger, IExactTimeService exactTimeService, IRulesetService rulesetService, IIpcService ipcService)
    {
        MainTimer.Tick += MainTimerOnTick;
        SettingsService = settingsService;
        ProfileService = profileService;
        Logger = logger;
        ExactTimeService = exactTimeService;
        RulesetService = rulesetService;
        IpcService = ipcService;

        IpcService.IpcProvider.CreateIpcJoint<IPublicLessonsService>(this);
        RulesetService.RegisterRuleHandler("classisland.lessons.timeState", TimeStateHandler);
        RulesetService.RegisterRuleHandler("classisland.lessons.currentSubject", CurrentSubjectHandler);
        RulesetService.RegisterRuleHandler("classisland.lessons.nextSubject", NextSubjectHandler);
        RulesetService.RegisterRuleHandler("classisland.lessons.previousSubject", PreviousSubjectHandler);
        CurrentTimeStateChanged += (sender, args) => RulesetService.NotifyStatusChanged();
        PropertyChanged += OnPropertyChanged;
        PropertyChanging += OnPropertyChanging;

        if (ProfileService is INotifyPropertyChanged observableProfileService)
        {
            _scheduleProfileServiceSubscription = Observable
                .FromEventPattern<PropertyChangedEventHandler, PropertyChangedEventArgs>(
                    handler => observableProfileService.PropertyChanged += handler,
                    handler => observableProfileService.PropertyChanged -= handler)
                .Where(x => x.EventArgs.PropertyName is nameof(ProfileService.Profile) or null or "")
                .Subscribe(_ => ObserveScheduleProfile());
        }
        ObserveScheduleProfile();


        CurrentTimeStateChanged += async (_, _) =>
        {
            Logger.LogInformation("发出时间状态改变事件。");
            await IpcService.BroadcastNotificationAsync(IpcRoutedNotifyIds.CurrentTimeStateChangedNotifyId);
        };
        OnClass += async (_, _) =>
        {
            Logger.LogInformation("发出上课事件。");
            await IpcService.BroadcastNotificationAsync(IpcRoutedNotifyIds.OnClassNotifyId);
        };
        OnBreakingTime += async (_, _) =>
        {
            Logger.LogInformation("发出下课事件。");
            await IpcService.BroadcastNotificationAsync(IpcRoutedNotifyIds.OnBreakingTimeNotifyId);
        };
        OnAfterSchool += async (_, _) =>
        {
            Logger.LogInformation("发出放学事件。");
            await IpcService.BroadcastNotificationAsync(IpcRoutedNotifyIds.OnAfterSchoolNotifyId);
        };

        ProcessLessons();  // 防止在课程服务初始化后因没有更新课表获取到错误的信息
        StartMainTimer();
    }

    private void OnPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(CurrentSubject))
        {
            RulesetService.NotifyStatusChanged();
        }

        if (args.PropertyName == nameof(CurrentClassPlan) && CurrentClassPlan != null)
        {
            CurrentClassPlan.ClassesChanged += CurrentClassPlanOnClassesChanged;
            CurrentClassPlan.RefreshIsChangedClass();
        }
    }

    private void OnPropertyChanging(object? sender, PropertyChangingEventArgs e)
    {
        if (e.PropertyName == nameof(CurrentClassPlan) && CurrentClassPlan != null)
        {
            CurrentClassPlan.ClassesChanged -= CurrentClassPlanOnClassesChanged;
        }
    }

    private void CurrentClassPlanOnClassesChanged(object? sender, EventArgs e)
    {
        
    }

    private bool CurrentSubjectHandler(object? settings)
    {
        if (settings is not CurrentSubjectRuleSettings s)
        {
            return false;
        }

        if (!ProfileService.Profile.Subjects.TryGetValue(s.SubjectId, out var subject))
        {
            return false;
        }

        return CurrentSubject == subject;
    }

    private bool PreviousSubjectHandler(object? settings)
    {
        if (settings is not CurrentSubjectRuleSettings s)
        {
            return false;
        }

        if (!ProfileService.Profile.Subjects.TryGetValue(s.SubjectId, out var subject))
        {
            return false;
        }

        var now = ExactTimeService.GetCurrentLocalDateTime().TimeOfDay;
        var layout = CurrentClassPlan?.TimeLayout;
        if (layout == null)
        {
            return false;
        }
        var prevClassTimeItem = layout.Layouts
            .Reverse()
            .FirstOrDefault(i =>
                i.TimeType == 0 &&
                i.EndTime < now);
        if (prevClassTimeItem == null)
        {
            return false;
        }
        var i0 = GetClassIndex(layout.Layouts.IndexOf(prevClassTimeItem));
        if (i0 >= 0 && CurrentClassPlan?.Classes.Count > i0 &&
            Profile.Subjects.TryGetValue(CurrentClassPlan.Classes[i0].SubjectId, out var prevSubject))
        {
            return prevSubject == subject;
        }

        return false;
    }

    private bool NextSubjectHandler(object? settings)
    {
        if (settings is not CurrentSubjectRuleSettings s)
        {
            return false;
        }

        if (!ProfileService.Profile.Subjects.TryGetValue(s.SubjectId, out var subject))
        {
            return false;
        }

        return NextClassSubject == subject;
    }

    private bool TimeStateHandler(object? settings)
    {
        if (settings is not TimeStateRuleSettings s)
        {
            return false;
        }

        return CurrentState == s.State ||
               (CurrentState == TimeState.AfterSchool && s.State == TimeState.None);
    }

    private void MainTimerOnTick(object? sender, EventArgs e)
    {
        using var scope = Logger.BeginScope("MainTimerTicked");
        using (Logger.BeginScope("PreTicked"))
        {
            PreMainTimerTicked?.Invoke(this, EventArgs.Empty);
        }
        using (Logger.BeginScope("ProcessLessons"))
        {
            ProcessLessons();
        }
        using (Logger.BeginScope("PostTicked"))
        {
            PostMainTimerTicked?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ProcessLessons()
    {
        LoadCurrentClassPlan();
        // 直接设置最终激活状态，避免每轮先停用再启用，反复触发日历刷新和通知同步。
        var currentTimeLayout = CurrentClassPlan?.TimeLayout;
        foreach (var (_, timeLayout) in Profile.TimeLayouts)
        {
            if (!timeLayout.IsActivatedManually)
            {
                timeLayout.IsActivated = ReferenceEquals(timeLayout, currentTimeLayout);
            }
        }
        foreach (var i in Profile.ClassPlans)
        {
            i.Value.IsActivated = currentTimeLayout != null && ReferenceEquals(i.Value, CurrentClassPlan);
        }

        // 预定所有需要更新的信息
        int? currentSelectedIndex = null;
        TimeState? currentState = null;
        Subject? currentSubject = null;
        Subject? nextClassSubject = null;
        ClassInfo? currentClassInfo = null;
        ClassInfo? nextClassInfo = null;
        TimeLayoutItem? currentTimeLayoutItem = null;
        TimeLayoutItem? nextClassTimeLayoutItem = null;
        TimeLayoutItem? nextBreakingTimeLayoutItem = null;
        TimeSpan? onClassLeftTime = null;
        TimeSpan? onBreakingTimeLeftTime = null;
        bool? isLessonConfirmed = null;
        bool? isClassPlanLoaded = null;

        var layout = CurrentClassPlan?.TimeLayout?.Layouts;
        if (layout == null) // 当前没有课表时，跳过获取信息
        {
            goto final;
        }

        // 开始获取信息
        isClassPlanLoaded = true;
        // Activate selected item
        CurrentClassPlan!.IsActivated = true;
        if (CurrentClassPlan.TimeLayout != null)
        {
            CurrentClassPlan.TimeLayout.IsActivated = true;
        }

        var now = ExactTimeService.GetCurrentLocalDateTime().TimeOfDay;
        var validTimeLayoutItems = CurrentClassPlan.ValidTimeLayoutItems;

        // 获取当前时间点信息
        currentTimeLayoutItem = validTimeLayoutItems.FirstOrDefault(i =>
            i.TimeType is 0 or 1 &&
            i.StartTime <= now &&
            i.EndTime >= now);
        if (currentTimeLayoutItem != null)
        {
            currentSelectedIndex = layout.IndexOf(currentTimeLayoutItem);
            if (currentTimeLayoutItem.TimeType == 0)
            {
                currentState = TimeState.OnClass;

                var i0 = GetClassIndex((int)currentSelectedIndex);
                if (i0 >= 0 && CurrentClassPlan.Classes.Count > i0)
                {
                    currentClassInfo = CurrentClassPlan.Classes[i0];
                    if (Profile.Subjects.TryGetValue(currentClassInfo.SubjectId, out var subject))
                    {
                        currentSubject = subject;
                    }
                }
            }
            else if (currentTimeLayoutItem.TimeType == 1)
            {
                currentSubject = Subject.Breaking;
                currentSubject.Name = currentTimeLayoutItem.BreakNameText;
                currentState = TimeState.Breaking;
            }
            isLessonConfirmed = true;
        }

        // 获取下节时间点信息
        nextClassTimeLayoutItem = validTimeLayoutItems.FirstOrDefault(i =>
            i.TimeType == 0 &&
            i.EndTime >= now);
        if (nextClassTimeLayoutItem != null)
        {
            var i0 = GetClassIndex(layout.IndexOf(nextClassTimeLayoutItem));
            if (i0 >= 0 && CurrentClassPlan.Classes.Count > i0)
            {
                nextClassInfo = CurrentClassPlan.Classes[i0];
                if (Profile.Subjects.TryGetValue(nextClassInfo.SubjectId, out var subject))
                {
                    nextClassSubject = subject;
                }
            }
        }
        nextBreakingTimeLayoutItem = validTimeLayoutItems.FirstOrDefault(i =>
            i.TimeType == 1 &&
            i.EndTime >= now);

        // 获取剩余时间信息
        if (currentState == TimeState.OnClass)
            onBreakingTimeLeftTime = nextBreakingTimeLayoutItem?.StartTime - now;
        else
            onClassLeftTime = nextClassTimeLayoutItem?.StartTime - now;

        if (nextClassTimeLayoutItem == null &&
            nextBreakingTimeLayoutItem == null)
            currentState = TimeState.AfterSchool;

    final:

        // 统一更新信息
        CurrentSelectedIndex = currentSelectedIndex ?? -1;
        CurrentState = currentState ?? TimeState.None;
        CurrentSubject = currentSubject ?? Subject.Fallback;
        NextClassSubject = nextClassSubject ?? Subject.Fallback;
        CurrentClassInfo = currentClassInfo;
        NextClassInfo = nextClassInfo;
        CurrentTimeLayoutItem = currentTimeLayoutItem ?? TimeLayoutItem.Empty;
        NextClassTimeLayoutItem = nextClassTimeLayoutItem ?? TimeLayoutItem.Empty;
        NextBreakingTimeLayoutItem = nextBreakingTimeLayoutItem ?? TimeLayoutItem.Empty;
        OnClassLeftTime = AtLeastZero(onClassLeftTime) ?? TimeSpan.Zero;
        OnBreakingTimeLeftTime = AtLeastZero(onBreakingTimeLeftTime) ?? TimeSpan.Zero;
        IsLessonConfirmed = isLessonConfirmed ?? false;
        IsClassPlanLoaded = isClassPlanLoaded ?? false;

        // 发出状态变更事件
        if (CurrentState != CurrentOverlayEventStatus)
        {
            CurrentTimeStateChanged?.Invoke(this, EventArgs.Empty);
            switch (CurrentState)
            {
                // 上课事件
                case TimeState.OnClass:
                    OnClass?.Invoke(this, EventArgs.Empty);
                    break;
                // 下课事件
                case TimeState.Breaking:
                    OnBreakingTime?.Invoke(this, EventArgs.Empty);
                    break;
                // 放学事件
                case TimeState.AfterSchool:
                    OnAfterSchool?.Invoke(this, EventArgs.Empty);
                    break;
                case TimeState.None:
                case TimeState.PrepareOnClass:
                default:
                    break;
            }
            CurrentOverlayEventStatus = CurrentState;
        }
    }

    static TimeSpan? AtLeastZero(TimeSpan? a) => a < TimeSpan.Zero ? TimeSpan.Zero : a;

    private int GetClassIndex(int index)
    {
        var layout = CurrentClassPlan?.TimeLayout?.Layouts;
        if (layout == null || index < 0 || index >= layout.Count || layout[index].TimeType != 0)
        {
            return -1;
        }

        var classIndex = 0;
        for (var i = 0; i < index; i++)
        {
            if (layout[i].TimeType == 0)
                classIndex++;
        }
        return classIndex;
    }

    public TimeState CurrentOverlayEventStatus
    {
        get;
        set => SetProperty(ref field, value);
    } = TimeState.None;

    private void LoadCurrentClassPlan()
    {
        ProfileService.Profile.RefreshTimeLayouts();
        var currentTime = ExactTimeService.GetCurrentLocalDateTime();
        if (Profile.TempClassPlanSetupTime.Date < currentTime.Date)  // 清除过期临时课表
        {
            Profile.TempClassPlanId = null;
        }
        ProfileService.CleanExpiredTempClassPlan(); // 清除过期的临时层

        // 清除过期的临时课表群
        ProfileService.ClearExpiredTempClassPlanGroup();

        // 检测是否启用课表加载
        if (!IsClassPlanEnabled)
        {   
            CurrentClassPlan = null;
            return;
        }

        CurrentClassPlan = GetClassPlanByDate(currentTime);
        if (Profile.OrderedSchedules.TryGetValue(currentTime.Date, out var orderedSchedule) 
            && Profile.ClassPlans.TryGetValue(orderedSchedule.ClassPlanId, out var classPlan)
            && classPlan.IsOverlay)
        {
            Profile.OverlayClassPlanId = orderedSchedule.ClassPlanId;
        }
        else
        {
            Profile.OverlayClassPlanId = null;
        }
    }

    private bool CheckClassPlan(ClassPlan plan, DateTime time)
    {
        if (plan.IsOverlay || !plan.IsEnabled)
            return false;
        
        if (plan.AssociatedGroup != ClassPlanGroup.GlobalGroupGuid &&
            plan.AssociatedGroup != Profile.SelectedClassPlanGroupId &&
            plan.AssociatedGroup != Profile.TempClassPlanGroupId)
        {
            return false;
        }

        return IsTimeRuleSatisfied(plan.TimeRule, time);
    }

    private bool IsTimeRuleSatisfied(TimeRule rule, DateTime time)
    {
        var date = DateOnly.FromDateTime(time);
        if (rule.AdditionalDates.Contains(date))
        {
            return true;
        }
        if (rule.ExcludedDates.Contains(date))
        {
            return false;
        }

        if (rule.RestrictsEnableRange
            && (rule.RangeStart > date || rule.RangeEnd < date))
        {
            return false;
        }

        switch (rule.Type)
        {
            case TimeRule.TimeRuleType.Weekly:
                if (rule.WeekDay != (int)time.DayOfWeek)
                {
                    return false;
                }
                if (rule.WeekCountDivTotal > SettingsService.Settings.MultiWeekRotationMaxCycle)
                    return false;
                if (rule.WeekCountDiv == 0)
                    return true;
                return rule.WeekCountDiv == GetCyclePosition(GetElapsedWeeks(time), rule.WeekCountDivTotal);
            case TimeRule.TimeRuleType.Date:
                return rule.EnableDates.Contains(date);
            case TimeRule.TimeRuleType.Loop:
                var days = (time.Date - Settings.SingleWeekStartTime).Days;
                return days % Math.Max(rule.LoopCycleDays, 1) == rule.LoopOffsetDays;
            default:
                return false;
        }
    }

    private int GetElapsedWeeks(DateTime date) =>
        (int)Math.Floor((date.Date - Settings.SingleWeekStartTime.Date).TotalDays / 7);

    private int GetCyclePosition(int elapsedWeeks, int cycleLength)
    {
        if (cycleLength < 2) return -1;
        var offset = Settings.MultiWeekRotationOffset.GetValueOrDefault(cycleLength);
        var position = (elapsedWeeks + offset) % cycleLength;
        // 在 C# 中，负数取模为负。
        return (position < 0 ? position + cycleLength : position) + 1;
    }

    /// <summary>
    /// 计算从指定时间起，在多个周期（2周 ~ 最大周期）中的循环位置。
    /// </summary>
    /// <param name="referenceTime">基准时间点。默认为当前时间。</param>
    /// <returns>
    /// 2-first, 1-based
    /// </returns>
    /// <remarks>
    /// 对称逻辑：WeekOffsetSettingsControl.SetMultiWeekRotationOffset()
    /// </remarks>
    public ObservableCollection<int> GetCyclePositionsByDate(DateTime? referenceTime = null)
    {
        referenceTime ??= ExactTimeService.GetCurrentLocalDateTime();
        var cyclePositions = new ObservableCollection<int>([-1, -1]);
        var totalElapsedWeeks = GetElapsedWeeks(referenceTime.Value);

        for (int cycleLength = 2; cycleLength <= Settings.MultiWeekRotationMaxCycle; cycleLength++)
        {
            cyclePositions.Add(GetCyclePosition(totalElapsedWeeks, cycleLength));
        }
        return cyclePositions;
    }

    public void StartMainTimer()
    {
        MainTimer.Start();
    }

    public void StopMainTimer()
    {
        MainTimer.Stop();
    }
}
