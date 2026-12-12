using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Icons;
using ClassIsland.Models;
using ClassIsland.Models.LiveActivities;
using ClassIsland.Platforms.Abstraction.Models.LiveActivities;
using ClassIsland.Services;
using ClassIsland.Services.LiveActivities;
using ClassIsland.Shared.Enums;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClassIsland.ViewModels.SettingsPages;

public enum LiveActivityPreviewPhase
{
    OnClass,
    Breaking,
    Upcoming,
    Stale
}

public partial class LiveActivitySettingsViewModel(
    SettingsService settingsService,
    IWeatherService? weatherService = null) : ObservableObject
{
    private static readonly LessonLiveActivityDetails CurrentLesson =
        new("数学", "A301", "14:10–14:55", "") { TeacherName = "张老师" };
    private static readonly LessonLiveActivityDetails NextLesson =
        new("物理", "A302", "15:10–15:55", "") { TeacherName = "张老师" };

    [ObservableProperty] private LiveActivityPreviewPhase _previewPhase;
    private Settings? _subscribedSettings;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsComponentSelected))]
    private LiveActivityComponentSettings? _selectedComponent;

    public SettingsService SettingsService { get; } = settingsService;

    public ObservableCollection<LiveActivityComponentSettings> Components =>
        SettingsService.Settings.LiveActivityComponents;

    public IReadOnlyList<LiveActivityComponentOption> AvailableKinds =>
        LiveActivityComponentSettings.AvailableKinds;

    public bool IsComponentSelected => SelectedComponent != null;

    public ObservableCollection<LiveActivityPreviewItem> PreviewItems { get; } = [];

    public ObservableCollection<LiveActivityPreviewRow> PreviewRows { get; } = [];

    public bool CanAddComponent => Components.Count < LiveActivityComponentSettings.MaximumComponents;

    private bool IsUpcoming => PreviewPhase is LiveActivityPreviewPhase.Breaking or LiveActivityPreviewPhase.Upcoming;

    private LessonLiveActivityDetails PreviewLesson => IsUpcoming ? NextLesson : CurrentLesson;

    private LessonLiveActivityDisplayOptions PreviewOptions =>
        LessonLiveActivitySettingsPolicy.GetDisplayOptions(SettingsService.Settings, IsUpcoming);

    public bool PreviewIsStale => PreviewPhase == LiveActivityPreviewPhase.Stale;

    public string PreviewPhaseText => PreviewPhase switch
    {
        LiveActivityPreviewPhase.Breaking => "课间休息",
        LiveActivityPreviewPhase.Upcoming => "即将上课",
        LiveActivityPreviewPhase.Stale => "待更新",
        _ => "正在上课"
    };

    public string PreviewPhaseGlyph => PreviewPhase switch
    {
        LiveActivityPreviewPhase.Breaking => FluentIcons.DrinkCoffeeFilled,
        LiveActivityPreviewPhase.Upcoming => FluentIcons.ClockRegular,
        LiveActivityPreviewPhase.Stale => FluentIcons.WarningFilled,
        _ => FluentIcons.BookFilled
    };

    public string PreviewTitle => PreviewShowPhase ? PreviewLesson.LessonName : PreviewPhaseText;

    public string PreviewCompactName => PreviewShowPhase ? PreviewLesson.LessonName : "";

    public string PreviewTrailingText => PreviewIsStale ? PreviewPhaseText : PreviewTitle;

    public string PreviewTimerLabel => IsUpcoming ? "距上课" : "距下课";

    public string PreviewRemainingTime => PreviewShowRemainingTime ? IsUpcoming ? "5:00" : "32:18" : "";

    public bool PreviewShowPhase => PreviewOptions.ShowSubjectName;

    public bool PreviewShowRemainingTime => !PreviewIsStale && PreviewOptions.ShowRemainingTime;

    public bool PreviewShowHeaderTimer => PreviewShowRemainingTime && !PreviewItems.Any(item => item.IsCourseTimer);

    public bool PreviewShowHeaderTitle => PreviewHasCustomLayout && PreviewShowPhase &&
                                          !PreviewItems.Any(item => item.IsSchedule && item.Text.Length > 0);

    public string PreviewLocation => !PreviewIsStale && PreviewOptions.ShowLocation ? PreviewLesson.Location : "";

    public string PreviewTeacherName => !PreviewIsStale && PreviewOptions.ShowTeacherName ? PreviewLesson.TeacherName : "";

    public string PreviewTimeRange => !PreviewIsStale && PreviewOptions.ShowTimeRange ? PreviewLesson.TimeText : "";

    public string PreviewInterval => PreviewPhase == LiveActivityPreviewPhase.Breaking && PreviewOptions.ShowTimeRange
        ? "14:55–15:10" : "";

    public bool PreviewHasDetails => PreviewTeacherName.Length > 0 || PreviewTimeRange.Length > 0;

    public bool PreviewHasMetadata => PreviewLocation.Length > 0 || PreviewHasDetails;

    public bool PreviewHasCustomLayout => SettingsService.Settings.IsLiveActivityLayoutCustomized && !PreviewIsStale;

    public bool PreviewHasCustomRows => PreviewRows.Count > 0;

    public bool PreviewShowProgress => PreviewPhase == LiveActivityPreviewPhase.OnClass;

    public double PreviewProgressValue => IsUpcoming ? 75 : 762.0 / 2700 * 100;

    partial void OnPreviewPhaseChanged(LiveActivityPreviewPhase value) => RefreshPreview();

    public void Activate()
    {
        if (_subscribedSettings != null)
        {
            return;
        }

        SettingsService.PropertyChanged += SettingsServiceOnPropertyChanged;
        SubscribeToSettings();
    }

    public void Deactivate()
    {
        SettingsService.PropertyChanged -= SettingsServiceOnPropertyChanged;
        if (_subscribedSettings != null)
        {
            _subscribedSettings.PropertyChanged -= SettingsOnPropertyChanged;
            _subscribedSettings = null;
        }
    }

    private void SettingsServiceOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsService.Settings))
        {
            SubscribeToSettings();
        }
    }

    private void SubscribeToSettings()
    {
        if (_subscribedSettings != null)
        {
            _subscribedSettings.PropertyChanged -= SettingsOnPropertyChanged;
        }

        _subscribedSettings = SettingsService.Settings;
        _subscribedSettings.PropertyChanged += SettingsOnPropertyChanged;
        NotifyComponentsChanged();
    }

    private void SettingsOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Settings.LiveActivityComponents) or
            nameof(Settings.IsLiveActivityLayoutCustomized))
        {
            NotifyComponentsChanged();
            SettingsService.SaveSettings("灵动岛展开态组件已更新");
        }
        else if (e.PropertyName == nameof(Settings.LastWeatherInfo) ||
                 e.PropertyName?.Contains("RealtimeNotification", StringComparison.Ordinal) == true)
        {
            RefreshPreview();
        }
    }

    private void NotifyComponentsChanged()
    {
        OnPropertyChanged(nameof(Components));
        OnPropertyChanged(nameof(CanAddComponent));
        AddComponentCommand.NotifyCanExecuteChanged();
        RefreshPreview();
    }

    private void RefreshPreview()
    {
        OnPropertyChanged(nameof(PreviewIsStale));
        OnPropertyChanged(nameof(PreviewPhaseText));
        OnPropertyChanged(nameof(PreviewPhaseGlyph));
        OnPropertyChanged(nameof(PreviewTitle));
        OnPropertyChanged(nameof(PreviewCompactName));
        OnPropertyChanged(nameof(PreviewTrailingText));
        OnPropertyChanged(nameof(PreviewTimerLabel));
        OnPropertyChanged(nameof(PreviewRemainingTime));
        OnPropertyChanged(nameof(PreviewShowPhase));
        OnPropertyChanged(nameof(PreviewShowRemainingTime));
        OnPropertyChanged(nameof(PreviewLocation));
        OnPropertyChanged(nameof(PreviewTeacherName));
        OnPropertyChanged(nameof(PreviewTimeRange));
        OnPropertyChanged(nameof(PreviewInterval));
        OnPropertyChanged(nameof(PreviewHasDetails));
        OnPropertyChanged(nameof(PreviewHasMetadata));
        OnPropertyChanged(nameof(PreviewHasCustomLayout));
        OnPropertyChanged(nameof(PreviewShowProgress));
        OnPropertyChanged(nameof(PreviewProgressValue));
        PreviewItems.Clear();
        PreviewRows.Clear();
        if (PreviewHasCustomLayout)
        {
            BuildPreviewRows();
        }
        OnPropertyChanged(nameof(PreviewHasCustomRows));
        OnPropertyChanged(nameof(PreviewShowHeaderTitle));
        OnPropertyChanged(nameof(PreviewShowHeaderTimer));
    }

    private void BuildPreviewRows()
    {
        var settings = SettingsService.Settings;
        var countdownNow = DateTime.Now;
        var now = countdownNow.Date + (IsUpcoming ? new TimeSpan(15, 5, 0) : new TimeSpan(14, 22, 42));
        var details = PreviewLesson;
        var phase = PreviewPhase switch
        {
            LiveActivityPreviewPhase.Breaking => TimeState.Breaking,
            LiveActivityPreviewPhase.Upcoming => TimeState.None,
            _ => TimeState.OnClass
        };
        var snapshot = new LessonsLiveActivitySnapshot(
            phase, "preview", details.LessonName, "", details.TimeText, "", IsUpcomingLesson: IsUpcoming)
        {
            ActivityDetails = details
        };
        var components = LiveActivityComponentSnapshotFactory.Create(
            settings, snapshot, now,
            weatherService?.GetWeatherTextByCode(settings.LastWeatherInfo.Current.Weather) ?? "",
            IsUpcoming ? null : NextLesson, PreviewOptions);

        var hasCourseTimer = false;
        var rows = new List<List<LiveActivityPreviewItem>>();
        foreach (var component in components ?? [])
        {
            var courseTimer = component.Kind == "countdown" && component.TargetTime == null;
            if (courseTimer && hasCourseTimer)
            {
                continue;
            }
            hasCourseTimer |= courseTimer;

            var item = new LiveActivityPreviewItem(component.Kind, courseTimer ? PreviewTimerLabel : component.Text,
                component.SecondaryText, component.Kind == "separator")
            {
                IsCourseTimer = courseTimer,
                Glyph = GetPreviewGlyph(component.SymbolName),
                ExtraText = component.ExtraText,
                IsSchedule = component.Kind == "schedule",
                IsCountdown = component.Kind == "countdown",
                ShowProgress = component.Kind == "schedule" && component.ShowProgress,
                ValueText = component.Kind == "countdown" ? GetCountdownPreview(component.TargetTime, countdownNow) : ""
            };
            if (component.Kind == "clock")
            {
                item = item with { Text = now.ToString("H:mm:ss", CultureInfo.InvariantCulture) };
            }

            if (!IsFullWidth(item) && rows.LastOrDefault() is { Count: 1 } previous && !IsFullWidth(previous[0]))
            {
                previous.Add(item);
            }
            else
            {
                rows.Add([item]);
            }
        }

        // 与原生展开态相同：优先保留前面的行，超过系统高度预算后不再显示后续组件。
        var usedHeight = 0;
        foreach (var row in rows)
        {
            var height = row.Max(x => x.EstimatedHeight);
            var nextHeight = usedHeight + (usedHeight > 0 ? 4 : 0) + height;
            if (nextHeight > 86)
            {
                break;
            }

            usedHeight = nextHeight;
            PreviewRows.Add(new LiveActivityPreviewRow(row));
            foreach (var item in row)
            {
                PreviewItems.Add(item);
            }
        }
    }

    private static bool IsFullWidth(LiveActivityPreviewItem item) => item.IsSchedule || item.Label == "text";

    private string GetCountdownPreview(double? targetTime, DateTime now)
    {
        if (targetTime == null)
        {
            return PreviewRemainingTime;
        }

        var remaining = DateTimeOffset.FromUnixTimeSeconds((long)targetTime.Value) - new DateTimeOffset(now);
        return remaining <= TimeSpan.Zero
            ? "已到日期"
            : $"{(int)remaining.TotalHours}:{remaining.Minutes:00}:{remaining.Seconds:00}";
    }

    private static string GetPreviewGlyph(string symbolName) => symbolName switch
    {
        "book.closed.fill" => FluentIcons.BookFilled,
        "calendar" => FluentIcons.CalendarRegular,
        "clock" => FluentIcons.ClockRegular,
        "hourglass" => FluentIcons.HourglassRegular,
        "text.alignleft" => FluentIcons.TextAlignLeftRegular,
        "sun.max.fill" => FluentIcons.WeatherSunnyRegular,
        "cloud.sun.fill" => FluentIcons.WeatherPartlyCloudyDayRegular,
        "cloud.snow.fill" => FluentIcons.WeatherSnowRegular,
        "cloud.bolt.rain.fill" => FluentIcons.WeatherThunderstormRegular,
        "cloud.rain.fill" => FluentIcons.WeatherRainRegular,
        "cloud.fog.fill" => FluentIcons.WeatherFogRegular,
        "cloud.fill" or "cloud" => FluentIcons.WeatherCloudyRegular,
        _ => ""
    };

    [RelayCommand(CanExecute = nameof(CanAddComponent))]
    private void AddComponent(LiveActivityComponentKind kind)
    {
        if (CanAddComponent && Enum.IsDefined(kind))
        {
            Components.Add(new LiveActivityComponentSettings { Kind = kind });
        }
    }

    [RelayCommand]
    private void RemoveComponent(LiveActivityComponentSettings component)
    {
        if (ReferenceEquals(SelectedComponent, component))
        {
            SelectedComponent = null;
        }
        Components.Remove(component);
    }

    [RelayCommand]
    private void MoveUp(LiveActivityComponentSettings component) => Move(component, -1);

    [RelayCommand]
    private void MoveDown(LiveActivityComponentSettings component) => Move(component, 1);

    private void Move(LiveActivityComponentSettings component, int offset)
    {
        var index = Components.IndexOf(component);
        var target = index + offset;
        if (index >= 0 && target >= 0 && target < Components.Count)
        {
            Components.Move(index, target);
        }
    }

    [RelayCommand]
    private void RestoreDefaults() =>
        SettingsService.Settings.LiveActivityComponents = LiveActivityComponentSettings.CreateDefault();
}

public sealed record LiveActivityPreviewItem(
    string Label,
    string Text,
    string SecondaryText,
    bool IsSeparator)
{
    public string Glyph { get; init; } = "";
    public string ExtraText { get; init; } = "";
    public string ValueText { get; init; } = "";
    public bool IsCountdown { get; init; }
    public bool IsCourseTimer { get; init; }
    public bool IsSchedule { get; init; }
    public bool ShowProgress { get; init; }
    public bool HasScheduleDetailRow => IsSchedule && Text.Length > 0 && SecondaryText.Length > 0 && ExtraText.Length > 0;
    internal int EstimatedHeight => IsSchedule
        ? 18 + (HasScheduleDetailRow ? 16 : 0) + (ShowProgress ? 7 : 0)
        : IsSeparator ? 14 : 16;
}

public sealed record LiveActivityPreviewRow(IReadOnlyList<LiveActivityPreviewItem> Items)
{
    public int Columns => Items.Count;
}
