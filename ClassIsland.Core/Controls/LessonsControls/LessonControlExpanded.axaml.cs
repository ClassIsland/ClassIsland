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
    private string _displayingLocation = "";
    private bool _attachedToVisualTree = false;
    private string _detailedInfoText = "";
    private double _progressPercent = 0.0;
    private readonly List<IDisposable> _classInfoSubscriptions = [];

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
        if (LessonsService != null)
        {
            LessonsService.PostMainTimerTicked -= LessonsServiceOnPostMainTimerTicked;
        }

        if (IsLiveUpdatingEnabled && _attachedToVisualTree)
        {
            LessonsService = IAppHost.GetService<ILessonsService>();
            ExactTimeService = IAppHost.GetService<IExactTimeService>();
            LessonsService.PostMainTimerTicked += LessonsServiceOnPostMainTimerTicked;
            LessonsServiceOnPostMainTimerTicked(null, EventArgs.Empty);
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

    public string DisplayingLocation
    {
        get => _displayingLocation;
        set => SetField(ref _displayingLocation, value);
    }

    private void UpdateSubject()
    {
        if (CurrentTimeLayoutItem == null)
        {
            return;
        }

        DisplayingSubject = CurrentTimeLayoutItem.TimeType == 1 ? Subject.Breaking : CurrentSubject;
        var location = ClassInfo?.EffectiveLocation;
        DisplayingLocation = CurrentTimeLayoutItem.TimeType == 1
            ? ""
            : string.IsNullOrWhiteSpace(location)
                ? CurrentSubject.Location
                : location;
    }

    private IExactTimeService? ExactTimeService { get; set; }

    /// <inheritdoc />
    public LessonControlExpanded()
    {
        InitializeComponent();

        this.GetObservable(IsLiveUpdatingEnabledProperty)
            .Subscribe(new AnonymousObserver<bool>(_ => OnIsLiveUpdatePropertyChanged()));
        this.GetObservable(CurrentTimeLayoutItemProperty).Subscribe(_ => UpdateSubject());
        this.GetObservable(ClassPlanProperty).Subscribe(_ => UpdateSubject());
        this.GetObservable(SubjectsProperty).Subscribe(_ => UpdateSubject());
        this.GetObservable(ClassInfoProperty).Subscribe(_ => UpdateClassInfoSubscriptions());
        AttachedToVisualTree += OnAttachedToVisualTree;
        DetachedFromVisualTree += OnDetachedFromVisualTree;
    }


    private void UpdateClassInfoSubscriptions()
    {
        foreach (var subscription in _classInfoSubscriptions)
        {
            subscription.Dispose();
        }

        _classInfoSubscriptions.Clear();
        if (!_attachedToVisualTree || ClassInfo == null)
        {
            return;
        }

        _classInfoSubscriptions.Add(ClassInfo.ObservableForProperty(x => x.SubjectId)
            .Subscribe(_ => UpdateSubject()));
        _classInfoSubscriptions.Add(ClassInfo.ObservableForProperty(x => x.EffectiveLocation)
            .Subscribe(_ => UpdateSubject()));
    }

    private void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        _attachedToVisualTree = true;
        UpdateClassInfoSubscriptions();
        UpdateLiveUpdateSettings();
    }
    
    private void OnDetachedFromVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        _attachedToVisualTree = false;
        UpdateClassInfoSubscriptions();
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
