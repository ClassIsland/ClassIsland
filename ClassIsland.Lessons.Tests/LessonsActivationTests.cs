using System.ComponentModel;
using System.Reflection;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Abstractions.Services.Management;
using ClassIsland.Models;
using ClassIsland.Services;
using ClassIsland.Shared;
using ClassIsland.Shared.Abstraction.Services;
using ClassIsland.Shared.Enums;
using ClassIsland.Shared.Models.Management;
using ClassIsland.Shared.Models.Profile;
using ClassIsland.ViewModels;
using dotnetCampus.Ipc.Pipes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ClassIsland.Lessons.Tests;

public sealed class LessonsActivationTests
{
    [Fact]
    public void TimerTicks_WithUnchangedSchedule_DoNotNotifyActivationOrRebuildCalendar()
    {
        using var fixture = new LessonsFixture();
        var calendar = fixture.CreateCalendar();
        calendar.ActivateCalendar();
        var days = calendar.CalendarDays;
        var week = calendar.WeekDays;
        var changes = new List<string?>();
        var calendarRefreshes = 0;
        calendar.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainViewViewModel.CalendarDays)) calendarRefreshes++;
        };
        fixture.Plan.PropertyChanged += RecordActivation;
        fixture.Layout.PropertyChanged += RecordActivation;

        try
        {
            for (var i = 0; i < 100; i++)
            {
                fixture.Now = fixture.Now.AddMilliseconds(50);
                fixture.Tick();
            }

            Assert.True(changes.Count == 0 && calendarRefreshes == 0,
                $"100 ticks raised {changes.Count} activation changes and {calendarRefreshes} calendar rebuilds.");
            Assert.Same(days, calendar.CalendarDays);
            Assert.Same(week, calendar.WeekDays);
            Assert.True(fixture.Plan.IsActivated);
            Assert.True(fixture.Layout.IsActivated);
            Assert.Equal(TimeState.OnClass, fixture.Lessons.CurrentState);
        }
        finally
        {
            calendar.DeactivateCalendar();
        }

        void RecordActivation(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(ClassPlan.IsActivated))
                changes.Add(args.PropertyName);
        }
    }

    [Fact]
    public void TimerTick_WhenPlanChanges_ActivatesOnlyTheNewPlanAndLayout()
    {
        using var fixture = new LessonsFixture();
        var layoutId = Guid.NewGuid();
        var nextLayout = new TimeLayout();
        fixture.Profile.TimeLayouts.Add(layoutId, nextLayout);
        var nextPlan = new ClassPlan { TimeLayoutId = layoutId };
        var nextPlanId = Guid.NewGuid();
        fixture.Profile.ClassPlans.Add(nextPlanId, nextPlan);
        fixture.Profile.TempClassPlanId = nextPlanId;
        fixture.Profile.TempClassPlanSetupTime = fixture.Now;

        fixture.Tick();

        Assert.Same(nextPlan, fixture.Lessons.CurrentClassPlan);
        Assert.False(fixture.Plan.IsActivated);
        Assert.False(fixture.Layout.IsActivated);
        Assert.True(nextPlan.IsActivated);
        Assert.True(nextLayout.IsActivated);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TimerTick_WhenLoadingDisabled_PreservesManualLayoutActivation(bool manual)
    {
        using var fixture = new LessonsFixture();
        fixture.Layout.IsActivatedManually = manual;
        fixture.Lessons.IsClassPlanEnabled = false;

        fixture.Tick();

        Assert.Null(fixture.Lessons.CurrentClassPlan);
        Assert.False(fixture.Plan.IsActivated);
        Assert.Equal(manual, fixture.Layout.IsActivated);
        Assert.False(fixture.Lessons.IsClassPlanLoaded);
    }

    [Fact]
    public void TimerTick_WhenCurrentPlanLosesItsLayout_DeactivatesThePlan()
    {
        using var fixture = new LessonsFixture();
        fixture.Plan.TimeLayoutId = Guid.NewGuid();

        fixture.Tick();

        Assert.Same(fixture.Plan, fixture.Lessons.CurrentClassPlan);
        Assert.False(fixture.Plan.IsActivated);
        Assert.False(fixture.Layout.IsActivated);
        Assert.False(fixture.Lessons.IsClassPlanLoaded);
    }

    [Fact]
    public void TimerTick_AcrossLessonBoundary_StillRaisesTimeStateChange()
    {
        using var fixture = new LessonsFixture();
        var afterSchoolEvents = 0;
        fixture.Lessons.OnAfterSchool += (_, _) => afterSchoolEvents++;
        fixture.Now = fixture.Now.Date.AddHours(9);

        fixture.Tick();
        fixture.Tick();

        Assert.Equal(TimeState.AfterSchool, fixture.Lessons.CurrentState);
        Assert.Equal(1, afterSchoolEvents);
        Assert.True(fixture.Plan.IsActivated);
        Assert.True(fixture.Layout.IsActivated);
    }

    [Fact]
    public void TimerTick_AfterBreak_UsesTheSecondLessonAndItsSubject()
    {
        using var fixture = new LessonsFixture();
        fixture.Profile.ScheduleType = ScheduleType.Schedule;
        var date = DateOnly.FromDateTime(fixture.Now);
        foreach (var hour in new[] { 8, 9 })
        {
            var subjectId = Guid.NewGuid();
            fixture.Profile.Subjects.Add(subjectId, new Subject { Name = $"Lesson {hour}" });
            fixture.Profile.ScheduleItems.Add(Guid.NewGuid(), new ScheduleItem
            {
                SubjectId = subjectId,
                StartTime = TimeSpan.FromHours(hour),
                EndTime = TimeSpan.FromHours(hour + 0.75),
                EnableRule = new TimeRule { Type = TimeRule.TimeRuleType.Date, EnableDates = [date] }
            });
        }

        fixture.Now = fixture.Now.Date.AddHours(8.9);
        fixture.Tick();
        Assert.Equal(TimeState.Breaking, fixture.Lessons.CurrentState);
        Assert.Equal("Lesson 9", fixture.Lessons.NextClassSubject.Name);
        var upcoming = fixture.Lessons.NextClassInfo;

        fixture.Now = fixture.Now.Date.AddHours(9.1);
        fixture.Tick();
        Assert.Equal(TimeState.OnClass, fixture.Lessons.CurrentState);
        Assert.Equal(2, fixture.Lessons.CurrentSelectedIndex);
        Assert.Equal("Lesson 9", fixture.Lessons.CurrentSubject?.Name);
        Assert.Same(upcoming, fixture.Lessons.CurrentClassInfo);
    }

    [Theory]
    [InlineData(-7, 0, 4)]
    [InlineData(-1, 1, 1)]
    [InlineData(7, 1, 3)]
    [InlineData(28, 0, 1)]
    public void WeeklyRule_MatchesCyclePositionWithOffset(int days, int offset, int expected)
    {
        using var fixture = new LessonsFixture();
        var settings = IAppHost.GetService<SettingsService>().Settings;
        settings.SingleWeekStartTime = fixture.Now.Date.AddDays(-days);
        settings.MultiWeekRotationMaxCycle = 4;
        settings.MultiWeekRotationOffset = [-1, -1, 0, 0, offset];
        fixture.Profile.TempClassPlanId = null;
        fixture.Plan.TimeRule = new TimeRule
        {
            Type = TimeRule.TimeRuleType.Weekly,
            WeekDay = (int)fixture.Now.DayOfWeek,
            WeekCountDivTotal = 4,
            WeekCountDiv = expected
        };

        Assert.Equal(expected, fixture.Lessons.GetCyclePositionsByDate(fixture.Now)[4]);
        Assert.Same(fixture.Plan, fixture.Lessons.GetClassPlanByDate(fixture.Now));
        Assert.Null(fixture.Lessons.GetClassPlanByDate(fixture.Now.AddDays(7)));
    }

    [Fact]
    public void ScheduleChanges_UpdateCurrentCourseLocationAndDisabledState()
    {
        using var fixture = new LessonsFixture();
        fixture.Profile.ScheduleType = ScheduleType.Schedule;
        var subjectId = Guid.NewGuid();
        fixture.Profile.Subjects.Add(subjectId, new Subject { Name = "数学", Location = "101" });
        var item = new ScheduleItem
        {
            SubjectId = subjectId,
            StartTime = TimeSpan.FromHours(8),
            EndTime = TimeSpan.FromHours(9),
            EnableRule = new TimeRule { Type = TimeRule.TimeRuleType.Date, EnableDates = [DateOnly.FromDateTime(fixture.Now)] }
        };
        fixture.Profile.ScheduleItems.Add(Guid.NewGuid(), item);
        fixture.Tick();
        Assert.Equal("101", fixture.Lessons.CurrentClassInfo?.EffectiveLocation);

        item.Location = "实验室";
        fixture.Tick();
        Assert.Equal("实验室", fixture.Lessons.CurrentClassInfo?.EffectiveLocation);

        item.IsEnabled = false;
        fixture.Tick();
        Assert.NotEqual(TimeState.OnClass, fixture.Lessons.CurrentState);
        Assert.Null(fixture.Lessons.CurrentClassInfo);
    }

    [Fact]
    public void ScheduleDateExceptions_InvalidateCachedPlanAndRestoreAdditionalDate()
    {
        using var fixture = new LessonsFixture();
        fixture.Profile.ScheduleType = ScheduleType.Schedule;
        var date = DateOnly.FromDateTime(fixture.Now);
        var item = new ScheduleItem
        {
            StartTime = TimeSpan.FromHours(8),
            EndTime = TimeSpan.FromHours(9),
            EnableRule = new TimeRule { Type = TimeRule.TimeRuleType.Date, EnableDates = [date] }
        };
        fixture.Profile.ScheduleItems.Add(Guid.NewGuid(), item);
        fixture.Tick();
        var invalidated = false;
        fixture.Lessons.ScheduleItemsInvalidated += (_, affected) => invalidated |= affected(date);

        item.EnableRule.ExcludedDates.Add(date);
        fixture.Tick();
        Assert.True(invalidated);
        Assert.Null(fixture.Lessons.CurrentClassPlan);

        item.EnableRule.AdditionalDates.Add(date);
        fixture.Tick();
        Assert.Single(fixture.Lessons.CurrentClassPlan!.Classes);
    }

    [Fact]
    public void TemporaryReplacement_ReplacesOnlyItsTargetDateAndRestoresOnRemoval()
    {
        using var fixture = new LessonsFixture();
        fixture.Profile.ScheduleType = ScheduleType.Schedule;
        var date = DateOnly.FromDateTime(fixture.Now);
        var originalId = Guid.NewGuid();
        var replacementId = Guid.NewGuid();
        fixture.Profile.ScheduleItems.Add(originalId, new ScheduleItem
        {
            EnableRule = new TimeRule { Type = TimeRule.TimeRuleType.Date, EnableDates = [date, date.AddDays(1)] }
        });
        fixture.Profile.ScheduleItems.Add(replacementId, new ScheduleItem
        {
            EnableRule = new TimeRule { Type = TimeRule.TimeRuleType.Date, EnableDates = [date] },
            ReplacementTarget = new ScheduleItemReplacementTarget(originalId, fixture.Now.Date)
        });

        Assert.Equal(replacementId, Assert.Single(fixture.Lessons.GetScheduleItemsByDate(date)).Key);
        Assert.Equal(originalId, Assert.Single(fixture.Lessons.GetScheduleItemsByDate(date.AddDays(1))).Key);

        fixture.Profile.ScheduleItems.Remove(replacementId);
        Assert.Equal(originalId, Assert.Single(fixture.Lessons.GetScheduleItemsByDate(date)).Key);
    }

    private sealed class LessonsFixture : IDisposable
    {
        private readonly IHost? _previousHost = IAppHost.Host;
        private readonly SynchronizationContext? _previousContext = SynchronizationContext.Current;
        private readonly QueuedSynchronizationContext _context = new();
        private readonly IHost _host;
        // 只注册 IPC 接口，不启动服务器；此库不支持释放尚未启动的 provider。
        private readonly IpcProvider _ipcProvider = new($"lessons-tests-{Guid.NewGuid():N}");
        private readonly IProfileService _profileService;
        private readonly Action<object?, EventArgs> _tick;

        public DateTime Now { get; set; } = new(2026, 10, 5, 8, 10, 0);
        public Profile Profile { get; } = new();
        public ClassPlan Plan { get; }
        public TimeLayout Layout { get; } = new()
        {
            Layouts = [new TimeLayoutItem
            {
                StartTime = TimeSpan.FromHours(8),
                EndTime = TimeSpan.FromHours(8.75),
                TimeType = 0
            }]
        };
        public LessonsService Lessons { get; }

        public LessonsFixture()
        {
            // 每轮课程更新后统一处理日历队列，模拟 UI 线程的刷新合并。
            SynchronizationContext.SetSynchronizationContext(_context);
            var layoutId = Guid.NewGuid();
            Profile.TimeLayouts.Add(layoutId, Layout);
            Plan = new ClassPlan { TimeLayoutId = layoutId };
            var planId = Guid.NewGuid();
            Profile.ClassPlans.Add(planId, Plan);
            Profile.TempClassPlanId = planId;
            Profile.TempClassPlanSetupTime = Now;

            _profileService = new TestProfileService { Profile = Profile };
            var clock = CreateProxy<IExactTimeService>(method => method.Name switch
            {
                "GetCurrentLocalDateTime" => Now,
                _ => throw new NotSupportedException(method.Name)
            });
            var rules = CreateProxy<IRulesetService>(method => method.Name switch
            {
                "RegisterRuleHandler" or "NotifyStatusChanged" => null,
                _ => throw new NotSupportedException(method.Name)
            });
            var ipc = CreateProxy<IIpcService>(method => method.Name switch
            {
                "get_IpcProvider" => _ipcProvider,
                "BroadcastNotificationAsync" => Task.CompletedTask,
                _ => throw new NotSupportedException(method.Name)
            });
            var settings = new SettingsService(NullLogger<SettingsService>.Instance, null!);
            var dateStateType = typeof(MainViewViewModel).Assembly
                .GetType("ClassIsland.Models.HomeDateSelectionState", throwOnError: true)!;
            _host = new HostBuilder().ConfigureServices(services => services
                .AddSingleton(clock)
                .AddSingleton(settings)
                .AddSingleton(dateStateType, Activator.CreateInstance(dateStateType, nonPublic: true)!)).Build();
            IAppHost.Host = _host;
            Lessons = new LessonsService(settings, _profileService,
                NullLogger<LessonsService>.Instance, clock, rules, ipc);
            Lessons.StopMainTimer();
            _tick = typeof(LessonsService)
                .GetMethod("MainTimerOnTick", BindingFlags.Instance | BindingFlags.NonPublic)!
                .CreateDelegate<Action<object?, EventArgs>>(Lessons);
        }

        public void Tick()
        {
            _tick(null, EventArgs.Empty);
            _context.Drain();
        }

        public MainViewViewModel CreateCalendar() =>
            new(new TestManagementService(), null!, null!, Lessons, _profileService);

        public void Dispose()
        {
            Lessons.StopMainTimer();
            IAppHost.Host = _previousHost;
            SynchronizationContext.SetSynchronizationContext(_previousContext);
            _host.Dispose();
        }
    }

    private sealed class QueuedSynchronizationContext : SynchronizationContext
    {
        private readonly Queue<Action> _callbacks = new();

        public override void Post(SendOrPostCallback callback, object? state) =>
            _callbacks.Enqueue(() => callback(state));

        public void Drain()
        {
            while (_callbacks.TryDequeue(out var callback)) callback();
        }
    }

    private sealed class TestProfileService : IProfileService
    {
        public string CurrentProfilePath { get; set; } = "Default.json";
        public Profile Profile { get; set; } = new();
        public bool IsCurrentProfileTrusted => true;
        public void CleanExpiredTempClassPlan() { }
        public void ClearExpiredTempClassPlanGroup() { }
        Task IProfileService.LoadProfileAsync() => throw new NotSupportedException();
        public void SaveProfile() => throw new NotSupportedException();
        public void SaveProfile(string filename) => throw new NotSupportedException();
        public Guid? CreateTempClassPlan(Guid id, Guid? timeLayoutId = null, DateTime? enableDateTime = null) =>
            throw new NotSupportedException();
        public Guid? CreateTempClassPlan(Guid id, Guid? timeLayoutId, DateTime? enableDateTime, bool createTempTimeLayout) =>
            throw new NotSupportedException();
        public Guid? ForkAndReplaceScheduleItem(Guid scheduleItemId, DateTime date) => throw new NotSupportedException();
        public bool ConvertScheduleItemReplacementToNormal(Guid scheduleItemId) => throw new NotSupportedException();
        public void ClearTempClassPlan() => throw new NotSupportedException();
        public void ConvertToStdClassPlan() => throw new NotSupportedException();
        public void ConvertToStdClassPlan(Guid id) => throw new NotSupportedException();
        public void SetupTempClassPlanGroup(Guid key, DateTime? expireTime = null) => throw new NotSupportedException();
        public void ClearTempClassPlanGroup() => throw new NotSupportedException();
        public void TrustCurrentProfile() => throw new NotSupportedException();
    }

    private sealed class TestManagementService : IManagementService
    {
        public bool IsManagementEnabled { get; set; }
        public ManagementVersions Versions { get; set; } = new();
        public ManagementManifest Manifest { get; set; } = new();
        public ManagementSettings Settings { get; } = new();
        public ManagementPolicy Policy { get; set; } = new();
        public ManagementCredentialConfig CredentialConfig { get; set; } = new();
        public ManagementClientPersistConfig Persist { get; } = new();
        public IManagementServerConnection? Connection => null;
        Task<bool> IManagementService.SetupManagement() => throw new NotSupportedException();
        void IManagementService.SaveSettings() => throw new NotSupportedException();
        public Task JoinManagementAsync(ManagementSettings settings) => throw new NotSupportedException();
        public Task ExitManagementAsync() => throw new NotSupportedException();
        public Task<bool> AuthorizeByLevel(AuthorizeLevel level) => throw new NotSupportedException();
    }

    private static T CreateProxy<T>(Func<MethodInfo, object?> handler) where T : class
    {
        var proxy = DispatchProxy.Create<T, CallbackDispatchProxy>();
        ((CallbackDispatchProxy)(object)proxy).Handler = handler;
        return proxy;
    }

    public class CallbackDispatchProxy : DispatchProxy
    {
        public Func<MethodInfo, object?> Handler { get; set; } = null!;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            Handler(targetMethod ?? throw new InvalidOperationException("Proxy method is unavailable."));
    }
}
