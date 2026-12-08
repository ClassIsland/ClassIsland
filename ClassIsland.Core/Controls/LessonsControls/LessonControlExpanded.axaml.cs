using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Reactive;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Assists;
using ClassIsland.Core.Models.AttachedSettings;
using ClassIsland.Shared;
using ClassIsland.Shared.Abstraction.Models;
using ClassIsland.Shared.Models.Profile;
using ReactiveUI;

namespace ClassIsland.Core.Controls.LessonsControls;

/// <summary>
/// LessonControlExpanded.xaml 的交互逻辑
/// </summary>
public partial class LessonControlExpanded : LessonControlBase, INotifyPropertyChanged
{
    public static readonly StyledProperty<bool> IsLiveUpdatingEnabledProperty = AvaloniaProperty.Register<LessonControlExpanded, bool>(
        nameof(IsLiveUpdatingEnabled));

    public bool IsLiveUpdatingEnabled
    {
        get => GetValue(IsLiveUpdatingEnabledProperty);
        set => SetValue(IsLiveUpdatingEnabledProperty, value);
    }

    private long _leftSeconds = 0;
    private long _totalSeconds = 0;
    private long _seconds = 0;
    private int _masterTabIndex = 0;
    private bool _extraInfo4ShowSeconds = false;
    private ILessonControlSettings? _settingsSource = new LessonControlAttachedSettings();
    private Subject _displayingSubject = Subject.Fallback;

    /// <summary>
    /// 当前课间对应的科目缓存。
    /// </summary>
    private Subject? _breakSubject;

    /// <summary>
    /// 当前订阅了属性变化的时间点，用于在切换或卸载时解除订阅。
    /// </summary>
    private TimeLayoutItem? _subscribedTimeLayoutItem;
    private bool _attachedToVisualTree = false;
    private string _detailedInfoText = "";
    private double _progressPercent = 0.0;

    public static readonly StyledProperty<int> DetailIndexProperty = AvaloniaProperty.Register<LessonControlExpanded, int>(
        nameof(DetailIndex));

    public int DetailIndex
    {
        get => GetValue(DetailIndexProperty);
        set => SetValue(DetailIndexProperty, value);
    }

    public ILessonsService? LessonsService { get; set; }

    public long Seconds
    {
        get => _seconds;
        set => SetField(ref _seconds, value);
    }

    public long TotalSeconds
    {
        get => _totalSeconds;
        set => SetField(ref _totalSeconds, value);
    }

    public long LeftSeconds
    {
        get => _leftSeconds;
        set => SetField(ref _leftSeconds, value);
    }

    public int MasterTabIndex
    {
        get => _masterTabIndex;
        set => SetField(ref _masterTabIndex, value);
    }

    public bool ExtraInfo4ShowSeconds
    {
        get => _extraInfo4ShowSeconds;
        set => SetField(ref _extraInfo4ShowSeconds, value);
    }

    public string DetailedInfoText
    {
        get => _detailedInfoText;
        set => SetField(ref _detailedInfoText, value);
    }

    public double ProgressPercent
    {
        get => _progressPercent;
        set
        {
            if (value.Equals(_progressPercent)) return;
            _progressPercent = value;
            OnPropertyChanged();
        }
    }

    private void OnIsLiveUpdatePropertyChanged()
    {
        UpdateLiveUpdateSettings();
    }

    private void UpdateLiveUpdateSettings()
    {
        if (IsLiveUpdatingEnabled && _attachedToVisualTree)
        {
            LessonsService = IAppHost.GetService<ILessonsService>();
            ExactTimeService = IAppHost.GetService<IExactTimeService>();
            LessonsService.PostMainTimerTicked += LessonsServiceOnPostMainTimerTicked;
        }
        else
        {
            if (LessonsService != null)
            {
                LessonsService.PostMainTimerTicked -= LessonsServiceOnPostMainTimerTicked;
            }
        }
    }

    public ILessonControlSettings? SettingsSource
    {
        get => _settingsSource;
        set => SetField(ref _settingsSource, value);
    }

    public Subject DisplayingSubject
    {
        get => _displayingSubject;
        set => SetField(ref _displayingSubject, value);
    }

    private void UpdateSubject()
    {
        if (CurrentTimeLayoutItem == null)
        {
            return;
        }

        // 课间没有对应的科目，显示名称来自当前时间点的自定义课间名称，
        // 不能使用静态的 Subject.Breaking（它只有默认名称「课间休息」）
        DisplayingSubject = CurrentTimeLayoutItem.TimeType == 1
            ? GetBreakSubject(CurrentTimeLayoutItem.BreakNameText)
            : CurrentSubject;
    }

    /// <summary>
    /// 当前课间对应的科目缓存，避免每次刷新都新建实例。
    /// </summary>
    private Subject GetBreakSubject(string breakName)
    {
        if (_breakSubject == null || _breakSubject.Name != breakName)
        {
            _breakSubject = new Subject
            {
                Initial = Subject.Breaking.Initial,
                Name = breakName
            };
        }

        return _breakSubject;
    }

    private void OnTimeLayoutItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TimeLayoutItem.BreakNameText) or nameof(TimeLayoutItem.TimeType))
        {
            UpdateSubject();
        }
    }

    /// <summary>
    /// 解除对当前时间点的属性变化订阅。
    /// </summary>
    private void UnsubscribeTimeLayoutItem()
    {
        if (_subscribedTimeLayoutItem == null)
        {
            return;
        }

        _subscribedTimeLayoutItem.PropertyChanged -= OnTimeLayoutItemPropertyChanged;
        _subscribedTimeLayoutItem = null;
    }

    private IExactTimeService? ExactTimeService { get; set; }

    /// <inheritdoc />
    public LessonControlExpanded()
    {
        InitializeComponent();

        this.GetObservable(IsLiveUpdatingEnabledProperty)
            .Subscribe(new AnonymousObserver<bool>(_ => OnIsLiveUpdatePropertyChanged()));
        this.GetObservable(CurrentTimeLayoutItemProperty).Subscribe(item =>
        {
            // 时间点的课间名称可能在档案设置里被修改，
            // 这里订阅其属性变化，名称变了就刷新缓存的科目。
            // 切换时间点时必须先解除旧时间点的订阅，
            // 否则档案长期持有的时间点会通过事件处理器保留已经退场的控件。
            UnsubscribeTimeLayoutItem();
            if (item != null)
            {
                item.PropertyChanged += OnTimeLayoutItemPropertyChanged;
                _subscribedTimeLayoutItem = item;
            }

            UpdateSubject();
        });
        this.GetObservable(ClassPlanProperty).Subscribe(_ => UpdateSubject());
        this.GetObservable(ClassInfoProperty).Subscribe(_ =>
        {
            ClassInfo.ObservableForProperty(x => x.SubjectId)
                .Subscribe(_ => UpdateSubject());
        });
        AttachedToVisualTree += OnAttachedToVisualTree;
        DetachedFromVisualTree += OnDetachedFromVisualTree;
    }


    private void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        _attachedToVisualTree = true;
        // 重新挂载时恢复对时间点的订阅，并刷新一次显示内容
        // （卸载期间课间名称可能被修改过）
        if (_subscribedTimeLayoutItem == null && CurrentTimeLayoutItem != null)
        {
            CurrentTimeLayoutItem.PropertyChanged += OnTimeLayoutItemPropertyChanged;
            _subscribedTimeLayoutItem = CurrentTimeLayoutItem;
        }

        UpdateSubject();
        UpdateLiveUpdateSettings();
    }
    
    private void OnDetachedFromVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        _attachedToVisualTree = false;
        // 控件退场时解除订阅，避免时间点通过事件处理器保留已经退场的控件
        UnsubscribeTimeLayoutItem();
        UpdateLiveUpdateSettings();
    }

    ~LessonControlExpanded()
    {
        if (LessonsService != null)
        {
            LessonsService.PostMainTimerTicked -= LessonsServiceOnPostMainTimerTicked;
        }
    }

    private Subject CurrentSubject => Subjects?.TryGetValue(ClassInfo?.SubjectId ?? Guid.Empty, out var value) == true ? value : Subject.Fallback;

    private void LessonsServiceOnPostMainTimerTicked(object? sender, EventArgs e)
    {
        SettingsSource =
            (ILessonControlSettings?)IAttachedSettingsHostService.GetAttachedSettingsByPriority<LessonControlAttachedSettings>(
                new Guid("58e5b69a-764a-472b-bcf7-003b6a8c7fdf"),
                CurrentSubject,
                CurrentTimeLayoutItem,
                GetClassPlan(this),
                ClassInfo?.CurrentTimeLayout) ??
            GetDefaultLessonControlSettings(this);

        if (ExactTimeService != null && CurrentTimeLayoutItem != null)
        {
            TotalSeconds = (long)CurrentTimeLayoutItem.Last.TotalSeconds;
            Seconds = (long)(ExactTimeService.GetCurrentLocalDateTime().TimeOfDay - CurrentTimeLayoutItem.StartTime).TotalSeconds;
            LeftSeconds = TotalSeconds - Seconds;
            
            var progressTick = MainWindowStylesAssist.GetIsProgressAccuracyReduced(this)
                ? Math.Max(5.0, TotalSeconds / 1000.0)
                : 1.0;
            var secondsTicked = Math.Round(Seconds / progressTick) * progressTick;
            ProgressPercent = TotalSeconds == 0 ? 0 : secondsTicked / TotalSeconds;
        }

        if (SettingsSource == null) 
            return;
        MasterTabIndex = LeftSeconds <= SettingsSource.CountdownSeconds &&
                         SettingsSource.IsCountdownEnabled &&
                         IsLiveUpdatingEnabled ? 1 : 0;
        ExtraInfo4ShowSeconds = SettingsSource.ExtraInfoType == 4 &&
                                LeftSeconds <= SettingsSource.ExtraInfo4ShowSecondsSeconds;
        if (ExtraInfo4ShowSeconds)
        {
            DetailIndex = 5;
        }
        else
        {
            DetailIndex = IsLiveUpdatingEnabled ? SettingsSource.ExtraInfoType : 0;
        }

        
    }

    #region INotifyPropertyChanged Impletion

    public event PropertyChangedEventHandler? PropertyChanged;

    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    protected bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }
    

    #endregion

    private void StyledElement_OnActualThemeVariantChanged(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            foreach (var control in DetailedInfoTabControl.Children)
            {
                control.InvalidateVisual();  // fixes https://github.com/ClassIsland/ClassIsland/issues/1468
            }
        });
    }
}
