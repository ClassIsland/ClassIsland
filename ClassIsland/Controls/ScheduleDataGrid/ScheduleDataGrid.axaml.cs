using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.ComponentModels;
using ClassIsland.Models;
using ClassIsland.Models.Profile;
using ClassIsland.Services;
using ClassIsland.Shared;
using ClassIsland.Shared.Models.Profile;
using DynamicData.Binding;
using ReactiveUI;

namespace ClassIsland.Controls.ScheduleDataGrid;

[PseudoClasses(":loaded")]
public partial class ScheduleDataGrid : TemplatedControl
{
    private static readonly DateTime MinSelectableDateValue = DateTime.MinValue.Date.AddDays(
        ((int)DayOfWeek.Sunday - (int)DateTime.MinValue.DayOfWeek + 7) % 7);
    private static readonly DateTime MaxSelectableDateValue = DateTime.MaxValue.Date.AddDays(
        -(((int)DateTime.MaxValue.DayOfWeek - (int)DayOfWeek.Saturday + 7) % 7));

    public DateTime MinSelectableDate => MinSelectableDateValue;
    public DateTime MaxSelectableDate => MaxSelectableDateValue;

    public static readonly ClassPlan EmptyClassPlan = new()
    {
        Name = ""
    };
    
    public static readonly StyledProperty<DateTime> SelectedDateProperty = AvaloniaProperty.Register<ScheduleDataGrid, DateTime>(
        nameof(SelectedDate), DateTime.Now);

    public DateTime SelectedDate
    {
        get => GetValue(SelectedDateProperty);
        set => SetValue(SelectedDateProperty, value);
    }

    public static readonly StyledProperty<int> WeekIndexProperty = AvaloniaProperty.Register<ScheduleDataGrid, int>(
        nameof(WeekIndex));

    public int WeekIndex
    {
        get => GetValue(WeekIndexProperty);
        set => SetValue(WeekIndexProperty, value);
    }

    public static readonly StyledProperty<WeekClassPlanRow> SelectedWeekClassPlanRowProperty = AvaloniaProperty.Register<ScheduleDataGrid, WeekClassPlanRow>(
        nameof(SelectedWeekClassPlanRow));

    public WeekClassPlanRow SelectedWeekClassPlanRow
    {
        get => GetValue(SelectedWeekClassPlanRowProperty);
        set => SetValue(SelectedWeekClassPlanRowProperty, value);
    }

    public static readonly StyledProperty<DateTime> ScheduleWeekViewBaseDateProperty = AvaloniaProperty.Register<ScheduleDataGrid, DateTime>(
        nameof(ScheduleWeekViewBaseDate));

    public DateTime ScheduleWeekViewBaseDate
    {
        get => GetValue(ScheduleWeekViewBaseDateProperty);
        set => SetValue(ScheduleWeekViewBaseDateProperty, value);
    }

    public static readonly StyledProperty<ClassPlan?> SelectedClassPlanProperty = AvaloniaProperty.Register<ScheduleDataGrid, ClassPlan?>(
        nameof(SelectedClassPlan));

    public ClassPlan? SelectedClassPlan
    {
        get => GetValue(SelectedClassPlanProperty);
        set => SetValue(SelectedClassPlanProperty, value);
    }

    public static readonly StyledProperty<ClassInfo?> SelectedClassInfoProperty = AvaloniaProperty.Register<ScheduleDataGrid, ClassInfo?>(
        nameof(SelectedClassInfo));

    public ClassInfo? SelectedClassInfo
    {
        get => GetValue(SelectedClassInfoProperty);
        set => SetValue(SelectedClassInfoProperty, value);
    }

    public static readonly AttachedProperty<SyncDictionaryList<Guid, TimeLayout>> TimeLayoutsProperty =
        AvaloniaProperty.RegisterAttached<ScheduleDataGrid, Control, SyncDictionaryList<Guid, TimeLayout>>("TimeLayouts", inherits: true);

    public static void SetTimeLayouts(Control obj, SyncDictionaryList<Guid, TimeLayout> value) => obj.SetValue(TimeLayoutsProperty, value);
    public static SyncDictionaryList<Guid, TimeLayout> GetTimeLayouts(Control obj) => obj.GetValue(TimeLayoutsProperty);

    public static readonly AttachedProperty<SyncDictionaryList<Guid, ClassPlan>> ClassPlansProperty =
        AvaloniaProperty.RegisterAttached<ScheduleDataGrid, Control, SyncDictionaryList<Guid, ClassPlan>>("ClassPlans", inherits: true);

    public static void SetClassPlans(Control obj, SyncDictionaryList<Guid, ClassPlan> value) => obj.SetValue(ClassPlansProperty, value);
    public static SyncDictionaryList<Guid, ClassPlan> GetClassPlans(Control obj) => obj.GetValue(ClassPlansProperty);

    public static readonly StyledProperty<int> SelectedClassInfoIndexProperty = AvaloniaProperty.Register<ScheduleDataGrid, int>(
        nameof(SelectedClassInfoIndex));

    public int SelectedClassInfoIndex
    {
        get => GetValue(SelectedClassInfoIndexProperty);
        set => SetValue(SelectedClassInfoIndexProperty, value);
    }

    public static readonly StyledProperty<DateTime> SelectedClassPlanDateProperty = AvaloniaProperty.Register<ScheduleDataGrid, DateTime>(
        nameof(SelectedClassPlanDate));

    public DateTime SelectedClassPlanDate
    {
        get => GetValue(SelectedClassPlanDateProperty);
        set => SetValue(SelectedClassPlanDateProperty, value);
    }

    public static readonly StyledProperty<string> TutorialContextIdProperty = AvaloniaProperty.Register<ScheduleDataGrid, string>(
        nameof(TutorialContextId), "");

    public string TutorialContextId
    {
        get => GetValue(TutorialContextIdProperty);
        set => SetValue(TutorialContextIdProperty, value);
    }

    public static readonly AttachedProperty<Guid> SelectedNewTimeLayoutIdProperty =
        AvaloniaProperty.RegisterAttached<ScheduleDataGrid, Control, Guid>("SelectedNewTimeLayoutId", inherits: true);

    public static void SetSelectedNewTimeLayoutId(Control obj, Guid value) => obj.SetValue(SelectedNewTimeLayoutIdProperty, value);
    public static Guid GetSelectedNewTimeLayoutId(Control obj) => obj.GetValue(SelectedNewTimeLayoutIdProperty);

    public static readonly RoutedEvent<ScheduleDataGridClassPlanEventArgs>
        OpenClassPlanSettingsRequestedEvent =
            RoutedEvent.Register<ScheduleDataGrid, ScheduleDataGridClassPlanEventArgs>(nameof(OpenClassPlanSettingsRequested), RoutingStrategies.Bubble);

    public static readonly StyledProperty<bool> IsLoadingProperty = AvaloniaProperty.Register<ScheduleDataGrid, bool>(
        nameof(IsLoading), true);

    public bool IsLoading
    {
        get => GetValue(IsLoadingProperty);
        private set => SetValue(IsLoadingProperty, value);
    }

    public static readonly StyledProperty<bool> IsReadonlyProperty = AvaloniaProperty.Register<ScheduleDataGrid, bool>(
        nameof(IsReadonly));

    public bool IsReadonly
    {
        get => GetValue(IsReadonlyProperty);
        set => SetValue(IsReadonlyProperty, value);
    }
    
    public event EventHandler<ScheduleDataGridClassPlanEventArgs> OpenClassPlanSettingsRequested
    {
        add => AddHandler(OpenClassPlanSettingsRequestedEvent, value);
        remove => RemoveHandler(OpenClassPlanSettingsRequestedEvent, value);
    }

    public event EventHandler<CreateClassPlanEventArgs>? CreateClassPlanEvent;
    
    public ObservableCollection<WeekClassPlanRow> WeekClassPlanRows { get; } = [];
    public ObservableCollection<DateTime> WeekDayDates { get; } = [default, default, default, default, default, default, default];

    public ObservableCollection<ClassPlan> ClassPlansCache { get; } = [EmptyClassPlan, EmptyClassPlan, EmptyClassPlan, EmptyClassPlan, EmptyClassPlan, EmptyClassPlan, EmptyClassPlan];

    private List<IDisposable> _updateObservers = [];
    private readonly IDisposable _selectedDateObserver;
    private readonly IDisposable _selectedClassInfoIndexObserver;
    private bool _resourcesReleased;
    
    public IProfileService ProfileService { get; } = IAppHost.GetService<IProfileService>(); 
    public ILessonsService LessonsService { get; } = IAppHost.GetService<ILessonsService>(); 
    public SettingsService SettingsService { get; } = IAppHost.GetService<SettingsService>();
    public ITutorialService TutorialService { get; } = IAppHost.GetService<ITutorialService>();

    private DataGrid? _mainDataGrid;
    private Button? _previousWeekButton;
    private Button? _nextWeekButton;

    private int _rowIndexPrev = -1;
    
    public ScheduleDataGrid()
    {
        AddHandler(ScheduleDataGridCellControl.ScheduleDataGridSelectionChangedEvent, DataGridWeekSchedule_OnScheduleDataGridSelectionChanged, RoutingStrategies.Bubble);
        SetValue(ScheduleDataGridCellControl.SubjectsListProperty,
            new SyncDictionaryList<Guid, Subject>(ProfileService.Profile.Subjects, Guid.NewGuid));
        SetValue(ScheduleDataGridCellControl.SubjectSelectionsProperty, new SubjectSelectionList(ProfileService.Profile));
        SetValue(TimeLayoutsProperty,
            new SyncDictionaryList<Guid, TimeLayout>(ProfileService.Profile.TimeLayouts, Guid.NewGuid));
        SetValue(ClassPlansProperty,
            new SyncDictionaryList<Guid, ClassPlan>(ProfileService.Profile.ClassPlans, Guid.NewGuid));
        _selectedDateObserver = this.GetObservable(SelectedDateProperty).Skip(1).Subscribe(_ => OnSelectedDateChanged());
        _selectedClassInfoIndexObserver = this.GetObservable(SelectedClassInfoIndexProperty).Skip(1).Subscribe(_ => UpdateSelectedClassInfoByIndex());
        Loaded += Control_OnLoaded;
        Unloaded += OnUnloaded;
        
    }

    private void OnSelectedDateChanged()
    {
        var clampedDate = CoerceSelectedDate(SelectedDate);
        if (clampedDate != SelectedDate)
        {
            SelectedDate = clampedDate;
            return;
        }

        RefreshWeekScheduleRows(true);
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        PseudoClasses.Set(":loaded", false);
        UnsubscribeAllObservers();
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        DetachTemplateHandlers();
        if (_resourcesReleased)
        {
            return;
        }

        _previousWeekButton = e.NameScope.Find<Button>("PART_ButtonPreviousWeek");
        if (_previousWeekButton != null)
        {
            _previousWeekButton.Click += ButtonPreviousWeek_OnClick;
        }
        _nextWeekButton = e.NameScope.Find<Button>("PART_ButtonNextWeek");
        if (_nextWeekButton != null)
        {
            _nextWeekButton.Click += ButtonNextWeek_OnClick;
        }

        _mainDataGrid = e.NameScope.Find<DataGrid>("PART_DataGridWeekSchedule");
        if (_mainDataGrid != null)
        {
            _mainDataGrid.SelectionChanged += MainDataGrid_OnSelectionChanged;
        }
    }

    private void DetachTemplateHandlers()
    {
        if (_previousWeekButton != null)
        {
            _previousWeekButton.Click -= ButtonPreviousWeek_OnClick;
            _previousWeekButton = null;
        }
        if (_nextWeekButton != null)
        {
            _nextWeekButton.Click -= ButtonNextWeek_OnClick;
            _nextWeekButton = null;
        }
        if (_mainDataGrid != null)
        {
            _mainDataGrid.SelectionChanged -= MainDataGrid_OnSelectionChanged;
            _mainDataGrid = null;
        }
    }

    private void MainDataGrid_OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_mainDataGrid != null && this.IsAttachedToVisualTree() && _mainDataGrid.SelectedIndex >= 0)
        {
            SelectedClassInfoIndex = _mainDataGrid.SelectedIndex;
        }
    }

    private void ButtonNextWeek_OnClick(object? sender, RoutedEventArgs e)
    {
        SelectedDate = AddDaysWithinSelectableRange(SelectedDate, 7);
        RefreshWeekScheduleRows(true);
        Dispatcher.UIThread.Post(() => IAppHost.GetService<ITutorialService>().PushToNextSentenceByTag("classisland.sdg.weekSwitcher.next"));
    }

    private void ButtonPreviousWeek_OnClick(object? sender, RoutedEventArgs e)
    {
        SelectedDate = AddDaysWithinSelectableRange(SelectedDate, -7);
        RefreshWeekScheduleRows(true);
        Dispatcher.UIThread.Post(() => IAppHost.GetService<ITutorialService>().PushToNextSentenceByTag("classisland.sdg.weekSwitcher.previous"));
    }

    private void Control_OnLoaded(object? sender, RoutedEventArgs e)
    {
        if (_resourcesReleased)
        {
            return;
        }

        PseudoClasses.Set(":loaded", true);
        RefreshWeekScheduleRows();
        Dispatcher.UIThread.Post(() =>
        {
            if (!_resourcesReleased)
            {
                IsLoading = false;
            }
        });
    }
    
    private (DataGridCell?, int) GetDataGridSelectedCell(DataGrid dataGrid)
    {
        var currentRow = dataGrid.FindDescendantOfType<DataGridRowsPresenter>()?
            .Children.OfType<DataGridRow>()
            .FirstOrDefault(r => r.FindDescendantOfType<DataGridCellsPresenter>()?
                .Children.Any(p => p.Classes.Contains(":current")) ?? false);
        var item = currentRow?.DataContext;

        var children = currentRow?.FindDescendantOfType<DataGridCellsPresenter>()?.Children;
        var currentCell = children?.OfType<DataGridCell>().FirstOrDefault(p => p.Classes.Contains(":current"));
        return (currentCell, currentCell != null ? children?.IndexOf(currentCell) ?? 0 : 0);
    }

    public void RefreshWeekScheduleRows(bool changeFromDate = false)
    {
        var selectedDate = CoerceSelectedDate(SelectedDate).Date;
        if (selectedDate != SelectedDate.Date)
        {
            SelectedDate = selectedDate;
            return;
        }

        var baseDate = selectedDate.AddDays(-(int)selectedDate.DayOfWeek);
        var rowIndex = SelectedClassInfoIndex;
        if (!changeFromDate || baseDate != ScheduleWeekViewBaseDate)
        {
            ScheduleWeekViewBaseDate = baseDate;
            List<ClassPlan?> classPlans = [];
            WeekClassPlanRows.Clear();
            var maxClasses = 0;
            for (var i = 0; i < 7; i++)
            {
                var classPlan = LessonsService.GetClassPlanByDate(baseDate.AddDays(i));
                WeekDayDates[i] = baseDate.AddDays(i);
                maxClasses = Math.Max(maxClasses, classPlan?.Classes.Count ?? 0);
                classPlans.Add(classPlan);
                ClassPlansCache[i] = classPlan ?? EmptyClassPlan;
            }

            for (var i = 0; i < maxClasses; i++)
            {
                var row = new WeekClassPlanRow()
                {
                    Sunday = TryGetClassInfo(classPlans[0], i),
                    Monday = TryGetClassInfo(classPlans[1], i),
                    Tuesday = TryGetClassInfo(classPlans[2], i),
                    Wednesday = TryGetClassInfo(classPlans[3], i),
                    Thursday = TryGetClassInfo(classPlans[4], i),
                    Friday = TryGetClassInfo(classPlans[5], i),
                    Saturday = TryGetClassInfo(classPlans[6], i),
                };
                WeekClassPlanRows.Add(row);
            }

            WeekIndex =
                (int)Math.Ceiling((baseDate.AddDays(6) - SettingsService.Settings.SingleWeekStartTime).TotalDays / 7);
            UpdateTimePoints();
            UpdateObservers();
            if (SelectedClassInfoIndex >= 0 && SelectedClassInfoIndex < WeekClassPlanRows.Count)
            {
                if (_mainDataGrid != null) _mainDataGrid.SelectedIndex = SelectedClassInfoIndex;
            }
        }

        if (!string.IsNullOrEmpty(TutorialContextId))
        {
            TutorialService.Context[$"classisland.sdg.{TutorialContextId}.isCurrentWeekFull"] =
                !ClassPlansCache.Contains(EmptyClassPlan);
            TutorialService.Context[$"classisland.sdg.{TutorialContextId}.isEmpty"] =
                ClassPlansCache.All(x => x == EmptyClassPlan);
        }
        
        UpdateUiSelection();

        return;

        ClassInfo TryGetClassInfo(ClassPlan? classPlan, int index)
        {
            if (classPlan != null && classPlan.Classes.Count > index)
            {
                return classPlan.Classes[index];
            }

            return ClassInfo.Empty;
        }
    }

    public void UpdateUiSelection()
    {
        if (_mainDataGrid == null)
        {
            return;
        }

        var currentColumn = _mainDataGrid.CurrentColumn;
        if (currentColumn == _mainDataGrid.Columns[(int)SelectedDate.DayOfWeek + 2] || _mainDataGrid.SelectedItem == null)
        {
            return;
        }
        _mainDataGrid.CurrentColumn = _mainDataGrid.Columns[(int)SelectedDate.DayOfWeek + 2];
    }

    private void UpdateTimePoints()
    {
        foreach (var row in WeekClassPlanRows)
        {
            row.TimePoint = TimeLayoutItem.Empty;
            row.SelectedInfo = ClassInfo.Empty;
        }
        var classPlan = SelectedClassPlan 
                        ?? ClassPlansCache[1] 
                        ?? ClassPlansCache.FirstOrDefault(x => x != null);
        if (classPlan == null)
        {
            return;
        }

        for (int i = 0; i < Math.Min(classPlan.Classes.Count, WeekClassPlanRows.Count); i++)
        {
            WeekClassPlanRows[i].TimePoint = classPlan.Classes[i].CurrentTimeLayoutItem;
            WeekClassPlanRows[i].SelectedInfo = classPlan.Classes[i];
        }
    }
    
    private void ButtonRefreshScheduleAdjustmentView_OnClick(object sender, RoutedEventArgs e)
    {
        RefreshWeekScheduleRows();
    }

    private ClassInfo? GetClassInfoFromRow(WeekClassPlanRow row, int index)
    {
        return index switch
        {
            0 => row.Sunday,
            1 => row.Monday,
            2 => row.Tuesday,
            3 => row.Wednesday,
            4 => row.Thursday,
            5 => row.Friday,
            6 => row.Saturday,
            _ => throw new ArgumentOutOfRangeException(nameof(index), index, null)
        };
    }

    private void DataGridWeekSchedule_OnScheduleDataGridSelectionChanged(object? sender, ScheduleDataGridSelectionChangedEventArgs e)
    {
        Console.WriteLine($"sel changed, {e.Date}, {e.ClassInfo.SubjectId}");
        SelectedClassInfo = e.ClassInfo;
        SelectedDate = e.Date;
        var index = Math.Clamp((SelectedDate - ScheduleWeekViewBaseDate).Days, 0, 6);
        SelectedClassPlan = ClassPlansCache.Count >= 7
            ? (ClassPlansCache[index] == EmptyClassPlan ? null : ClassPlansCache[index])
            : null;
        UpdateTimePoints();
    }

    private void UpdateSelectedClassInfoByIndex()
    {
        if (SelectedClassInfoIndex < 0 || SelectedClassInfoIndex >= WeekClassPlanRows.Count || !this.IsAttachedToVisualTree())
        {
            return;
        }

        var row = WeekClassPlanRows[SelectedClassInfoIndex];
        SelectedClassInfo = SelectedDate.DayOfWeek switch
        {
            DayOfWeek.Sunday => row.Sunday,
            DayOfWeek.Monday => row.Monday,
            DayOfWeek.Tuesday => row.Tuesday,
            DayOfWeek.Wednesday => row.Wednesday,
            DayOfWeek.Thursday => row.Thursday,
            DayOfWeek.Friday => row.Friday,
            DayOfWeek.Saturday => row.Saturday,
            _ => throw new ArgumentOutOfRangeException()
        };
        UpdateTimePoints();
    }

    private void UpdateObservers()
    {
        UnsubscribeAllObservers();
        foreach (var classPlan in ClassPlansCache)
        {
            var observer = classPlan.Classes.ObserveCollectionChanges()
                .Subscribe(_ => RefreshWeekScheduleRows());
            _updateObservers.Add(observer);
        }
        foreach (var (_, classPlan) in ProfileService.Profile.ClassPlans)
        {
            var observer = classPlan.TimeRule.WhenAnyPropertyChanged()
                .Subscribe(x => RefreshWeekScheduleRows());
            _updateObservers.Add(observer);
        }

        var globalObserver = ProfileService.Profile.ClassPlans.ObserveCollectionChanges()
            .Subscribe(_ => RefreshWeekScheduleRows());
        _updateObservers.Add(globalObserver);
        var profileObserver = ProfileService.Profile.WhenAnyPropertyChanged()
            .Subscribe(_ => RefreshWeekScheduleRows());
        _updateObservers.Add(profileObserver);
    }

    private void UnsubscribeAllObservers()
    {
        foreach (var observer in _updateObservers)
        {
            observer.Dispose();
        }
        _updateObservers.Clear();
    }

    public void ReleaseResources()
    {
        if (_resourcesReleased)
        {
            return;
        }

        _resourcesReleased = true;
        Loaded -= Control_OnLoaded;
        Unloaded -= OnUnloaded;
        RemoveHandler(ScheduleDataGridCellControl.ScheduleDataGridSelectionChangedEvent,
            DataGridWeekSchedule_OnScheduleDataGridSelectionChanged);
        DetachTemplateHandlers();
        UnsubscribeAllObservers();
        _selectedDateObserver.Dispose();
        _selectedClassInfoIndexObserver.Dispose();
        ScheduleDataGridCellControl.GetSubjectsList(this).Dispose();
        ScheduleDataGridCellControl.GetSubjectSelections(this).Dispose();
        GetTimeLayouts(this).Dispose();
        GetClassPlans(this).Dispose();
        CreateClassPlanEvent = null;
    }

    public void ScrollIntoCurrentView()
    {
        if (SelectedClassInfoIndex < 0 || SelectedClassInfoIndex >= WeekClassPlanRows.Count)
        {
            return;
        }
        _mainDataGrid?.ScrollIntoView(WeekClassPlanRows[SelectedClassInfoIndex], _mainDataGrid.Columns[(int)SelectedDate.DayOfWeek + 2]);
    }

    public void CreateClassPlanByDate(DateTime date)
    {
        var selectedDate = CoerceSelectedDate(date);
        SelectedDate = selectedDate;
        SelectedClassInfoIndex = 0;
        CreateClassPlanEvent?.Invoke(this, new CreateClassPlanEventArgs()
        {
            Date = selectedDate
        });
    }

    private static DateTime AddDaysWithinSelectableRange(DateTime date, int days)
    {
        var dateOnly = date.Date;
        if (days > 0 && MaxSelectableDateValue - dateOnly < TimeSpan.FromDays(days))
        {
            return MaxSelectableDateValue;
        }

        if (days < 0 && dateOnly - MinSelectableDateValue < TimeSpan.FromDays(-days))
        {
            return MinSelectableDateValue;
        }

        return CoerceSelectedDate(date.AddDays(days));
    }

    private static DateTime CoerceSelectedDate(DateTime date)
    {
        var dateOnly = date.Date;
        if (dateOnly < MinSelectableDateValue)
        {
            return MinSelectableDateValue;
        }

        return dateOnly > MaxSelectableDateValue ? MaxSelectableDateValue : date;
    }
}
