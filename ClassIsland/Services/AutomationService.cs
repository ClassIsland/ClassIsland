using System;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;
using ClassIsland.Core.Abstractions.Services;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Linq;
using ClassIsland.Shared.Helpers;
using CommunityToolkit.Mvvm.ComponentModel;
using ClassIsland.Core.Attributes;
using ClassIsland.Shared;
using System.Text.Json;
using ClassIsland.Core;
using ClassIsland.Core.Abstractions.Automation;
using ClassIsland.Core.Models.Automation;
using ClassIsland.Models;
using Microsoft.Extensions.DependencyInjection;
using ClassIsland.Shared.Enums;
using ClassIsland.Shared.Models.Automation;
using ClassIsland.Shared.Models.Profile;
namespace ClassIsland.Services;

/// <inheritdoc cref="IAutomationService"/>
public class AutomationService : ObservableRecipient, IAutomationService
{
    public static readonly string AutomationConfigsFolderPath =
        Path.Combine(CommonDirectories.AppConfigPath, "Automations");

    public string CurrentConfigPath =>
        Path.GetFullPath(Path.Combine(AutomationConfigsFolderPath,
            SettingsService.Settings.CurrentAutomationConfig + ".json"));

    readonly ILogger<AutomationService> Logger;
    readonly IRulesetService RulesetService;
    readonly SettingsService SettingsService;
    readonly IActionService ActionService;
    readonly IWindowRuleService WindowRuleService;
    readonly IProfileService ProfileService;
    readonly ILessonsService LessonsService;
    readonly IExactTimeService ExactTimeService;

    public AutomationService(ILogger<AutomationService> logger, IRulesetService rulesetService, SettingsService settingsService,
        IActionService actionService, IWindowRuleService windowRuleService, IProfileService profileService, ILessonsService lessonsService,
        IExactTimeService exactTimeService) : base()
    {
        Logger = logger;
        RulesetService = rulesetService;
        SettingsService = settingsService;
        ActionService = actionService;
        WindowRuleService = windowRuleService;
        ProfileService = profileService;
        LessonsService = lessonsService;
        ExactTimeService = exactTimeService;

        LoadConfig();
        RefreshConfigs();

        SettingsService.Settings.PropertyChanging += (_, e) =>
        {
            if (e.PropertyName == nameof(Settings.CurrentAutomationConfig))
            {
                InterruptAllWorkflows();
                SaveConfig("切换自动化配置文件。");
            }
        };
        SettingsService.Settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Settings.CurrentAutomationConfig))
                LoadConfig();
            else if (e.PropertyName == nameof(Settings.IsAutomationEnabled) &&
                     !SettingsService.Settings.IsAutomationEnabled)
                InterruptAllWorkflows();
        };

        if (App.ApplicationCommand.Safe) return;
        // 注意：以下代码在安全模式下不会运行。

        LastActionRunTime = ExactTimeService.GetCurrentLocalDateTime();
        LessonsService.PostMainTimerTicked += LessonsServiceOnPostMainTimerTicked;
        RulesetService.StatusUpdated += RulesetServiceOnStatusUpdated;
    }

#region 时间点行动

    /// <summary>
    /// 时间点行动：自动触发行动。
    /// </summary>
    void LessonsServiceOnPostMainTimerTicked(object? sender, EventArgs e)
    {
        if (!ProfileService.IsCurrentProfileTrusted) return;

        var currentTime = ExactTimeService.GetCurrentLocalDateTime();
        var lastRunTime = LastActionRunTime;
        var lastTimeOfDay = lastRunTime.TimeOfDay;
        var currentTimeOfDay = currentTime.TimeOfDay;
        // 只有日期真正前进时才算跨过午夜。
        // 同一日期内时间回退通常是因为时钟或时区偏移被调整，
        // 此时不能当作跨零点处理，否则会一次性触发当天全部的时间点行动。
        var isNewDay = currentTime.Date > lastRunTime.Date;
        var isClockRollback = currentTime.Date == lastRunTime.Date && currentTimeOfDay < lastTimeOfDay;

        List<TimeLayoutItem>? triggerActions = null;
        // 当前课表为空说明课表加载被关闭，或当天没有课表安排，
        // 此时不应触发任何行动（包括跨零点需要补发的前一天的行动）
        var currentLayouts = LessonsService.CurrentClassPlan?.TimeLayout?.Layouts;
        if (!isClockRollback && currentLayouts != null)
        {
            if (isNewDay)
            {
                // 跨零点时区间被分成两段：
                // 上一轮到午夜之间的时间点属于前一天，要用上一轮实际生效的时间表判断；
                // 午夜之后的时间点属于当天，用当前课表判断。
                // 否则新课表里的晚间行动会被当成昨天遗漏的行动，提前近一天触发。
                triggerActions = [];
                if (_lastTickActionTimeLayoutItems != null)
                {
                    triggerActions.AddRange(_lastTickActionTimeLayoutItems.Where(x => x.StartTime > lastTimeOfDay));
                }

                triggerActions.AddRange(currentLayouts.Where(x => x.TimeType == 3 && x.StartTime <= currentTimeOfDay));
            }
            else
            {
                triggerActions = currentLayouts
                    .Where(x => x.TimeType == 3 && x.StartTime > lastTimeOfDay && x.StartTime <= currentTimeOfDay)
                    .ToList();
            }
        }

        // 记录本轮实际生效的时间点行动，供下一轮跨零点时使用。
        // 不能在跨零点时按日期重新查询课表：课程服务在发出本事件前已经清理了
        // 过期的临时课表与到期的课表群，重新查询拿到的并不是前一天实际生效的课表。
        _lastTickActionTimeLayoutItems = currentLayouts?.Where(x => x.TimeType == 3).ToList();

        LastActionRunTime = currentTime;
        if (triggerActions == null) return;

        foreach (var i in triggerActions)
        {
            if (i.ActionSet == null) continue;

            Logger.LogInformation("触发时间点行动：{}/[{}]", LessonsService.CurrentClassPlan?.TimeLayout?.Name, i.StartTime);
            ActionService.InvokeActionSetAsync(i.ActionSet, false);
        }
    }

#endregion

#region 自动化工作流

    /// <summary>
    /// 自动化工作流：触发器触发，（规则集满足），触发行动。
    /// </summary>
    void TriggerTriggered(object? sender, EventArgs e)
    {
        if (!SettingsService.Settings.IsAutomationEnabled) return;
        if (sender is not TriggerBase trigger) return;
        var workflow = trigger.AssociatedWorkflow;

        if (!workflow.ActionSet.IsEnabled) return;
        if (workflow.ActionSet.IsRevertEnabled && workflow.ActionSet.Status != ActionSetStatus.Normal)
        {
            return;
        }

        Logger.LogTrace("工作流 {} 由触发器 {} 触发", workflow.ActionSet.Name, trigger);
        if (workflow.IsConditionEnabled && !RulesetService.IsRulesetSatisfied(workflow.Ruleset))
            return;
        ActionService.InvokeActionSetAsync(workflow.ActionSet);
    }

    /// <summary>
    /// 自动化工作流：触发器恢复，恢复行动。
    /// </summary>
    void TriggerTriggeredRevert(object? sender, EventArgs e)
    {
        if (!SettingsService.Settings.IsAutomationEnabled) return;
        if (sender is not TriggerBase trigger) return;
        var workflow = trigger.AssociatedWorkflow;

        if (workflow.ActionSet.Status != ActionSetStatus.IsOn)
        {
            return;
        }

        Logger.LogTrace("工作流 {} 由触发器 {} 触发恢复", workflow.ActionSet.Name, trigger);
        ActionService.RevertActionSetAsync(workflow.ActionSet);
    }

    /// <summary>
    /// 自动化工作流：规则集不再满足，恢复行动。
    /// </summary>
    void RulesetServiceOnStatusUpdated(object? sender, EventArgs e)
    {
        if (!SettingsService.Settings.IsAutomationEnabled) return;

        foreach (var workflow in Workflows.Where(x => x is
                     { ActionSet: { Status: ActionSetStatus.IsOn, IsRevertEnabled: true }, IsConditionEnabled: true }))
        {
            if (RulesetService.IsRulesetSatisfied(workflow.Ruleset) || workflow.ActionSet.Status != ActionSetStatus.IsOn)
                continue;
            ActionService.RevertActionSetAsync(workflow.ActionSet);
        }
    }

#endregion

#region 配置文件

    void LoadConfig()
    {
        // 释放当前加载的工作流
        foreach (var i in Workflows)
        {
            UnloadWorkflow(i);
        }

        Workflows.CollectionChanged -= WorkflowsOnCollectionChanged;

        if (File.Exists(CurrentConfigPath))
        {
            Workflows = ConfigureFileHelper.LoadConfig<ObservableCollection<Workflow>>(CurrentConfigPath);
        }
        else
        {
            Workflows = ConfigureFileHelper.CopyObject(new ObservableCollection<Workflow>());
            SaveConfig("新建自动化配置");
        }

        if (App.ApplicationCommand.Safe) return;
        // 注意：以下代码在安全模式下不会运行。

        foreach (var i in Workflows)
        {
            LoadWorkflow(i);
        }

        Workflows.CollectionChanged += WorkflowsOnCollectionChanged;
    }

    public void SaveConfig(string note = "")
    {
        Logger.LogDebug(note == "" ? "写入自动化配置（{}.json）" : "写入自动化配置（{}.json）：{note}",
            SettingsService.Settings.CurrentAutomationConfig, note);
        ConfigureFileHelper.SaveConfig(CurrentConfigPath, Workflows);
    }

    public void RefreshConfigs()
    {
        Configs = Directory.GetFiles(AutomationConfigsFolderPath, "*.json")
            .Select(x => Path.GetFileNameWithoutExtension(x))
            .ToList();
    }

    void ActionSetOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not ActionSet actionSet) return;
        if (e.PropertyName == nameof(ActionSet.Status) && !actionSet.IsWorking)
            SaveConfig($"行动组“{actionSet.Name}”的状态改变。");
    }

    void InterruptAllWorkflows()
    {
        foreach (var x in Workflows)
        {
            ActionService.InterruptActionSetAsync(x.ActionSet);
        }
    }

#endregion

#region 加载工作流

    void WorkflowsOnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                foreach (Workflow workflow in e.NewItems!)
                {
                    LoadWorkflow(workflow);
                }

                break;
            case NotifyCollectionChangedAction.Remove:
                foreach (Workflow workflow in e.OldItems!)
                {
                    UnloadWorkflow(workflow);
                }

                break;
            case NotifyCollectionChangedAction.Replace:
                break;
            case NotifyCollectionChangedAction.Move:
                break;
            case NotifyCollectionChangedAction.Reset:
                break;
            default:
                throw new ArgumentOutOfRangeException();
        }
    }

    void UnloadWorkflow(Workflow workflow)
    {
        // Logger.LogInformation("卸载工作流 {}", workflow.ActionSet.Name);
        workflow.Unload();
        foreach (var trigger in workflow.Triggers)
        {
            UnloadTrigger(workflow, trigger);
        }

        Logger.LogDebug("成功卸载工作流 {}", workflow.ActionSet.Name);
    }

    void LoadWorkflow(Workflow workflow)
    {
        // Logger.LogInformation("加载工作流 {}", workflow.ActionSet.Name);
        workflow.Triggers.CollectionChanged += TriggersOnCollectionChanged;
        workflow.ActionSet.PropertyChanged += ActionSetOnPropertyChanged;
        workflow.Unloading += WorkflowOnUnloading;

        foreach (var trigger in workflow.Triggers)
        {
            LoadTrigger(workflow, trigger);
        }

        Logger.LogDebug("成功加载工作流 {}", workflow.ActionSet.Name);
        return;

        void WorkflowOnUnloading(object? sender, EventArgs e)
        {
            workflow.Unloading -= WorkflowOnUnloading;
            workflow.ActionSet.PropertyChanged -= ActionSetOnPropertyChanged;
            workflow.Triggers.CollectionChanged -= TriggersOnCollectionChanged;
        }

        void TriggersOnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    foreach (TriggerSettings trigger in e.NewItems!)
                    {
                        LoadTrigger(workflow, trigger);
                    }

                    break;
                case NotifyCollectionChangedAction.Remove:
                    foreach (TriggerSettings trigger in e.OldItems!)
                    {
                        UnloadTrigger(workflow, trigger);
                    }

                    break;
                case NotifyCollectionChangedAction.Replace:
                    break;
                case NotifyCollectionChangedAction.Move:
                    break;
                case NotifyCollectionChangedAction.Reset:
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }
    }

#endregion

#region 加载触发器

    void LoadTrigger(Workflow workflow, TriggerSettings trigger, bool registerUnloading = true)
    {
        if (trigger.TriggerInstance != null)
        {
            return;
        }

        // Logger.LogDebug("加载触发器 {}/{}", workflow.ActionSet.Name, trigger.Id);
        var settings = trigger.Settings;
        trigger.TriggerInstance = ActivateTrigger(trigger.AssociatedTriggerInfo, ref settings);
        trigger.Settings = settings;
        trigger.PropertyChanged += TriggerOnPropertyChanged;
        trigger.Unloading += TriggerOnUnloading;
        if (trigger.TriggerInstance == null)
        {
            return;
        }

        trigger.TriggerInstance.AssociatedWorkflow = workflow;
        trigger.TriggerInstance.Triggered += TriggerTriggered;
        trigger.TriggerInstance.TriggeredRevert += TriggerTriggeredRevert;
        trigger.TriggerInstance.Loaded();

        Logger.LogDebug("成功加载触发器 {}/{}", workflow.ActionSet.Name, trigger.Id);
        return;

        void TriggerOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(trigger.Id))
            {
                return;
            }

            UnloadTrigger(workflow, trigger);
            LoadTrigger(workflow, trigger, false);
        }

        void TriggerOnUnloading(object? sender, EventArgs e)
        {
            trigger.Unloading -= TriggerOnUnloading;
            trigger.PropertyChanged -= TriggerOnPropertyChanged;
        }
    }

    void UnloadTrigger(Workflow workflow, TriggerSettings trigger)
    {
        if (trigger.TriggerInstance == null)
        {
            return;
        }

        // Logger.LogDebug("卸载触发器 {}/{}", workflow.ActionSet.Name, trigger.Id);
        trigger.Unload();
        trigger.TriggerInstance.UnLoaded();
        trigger.TriggerInstance.Triggered -= TriggerTriggered;
        trigger.TriggerInstance.TriggeredRevert -= TriggerTriggeredRevert;
        trigger.TriggerInstance = null;
        Logger.LogDebug("成功卸载触发器 {}/{}", workflow.ActionSet.Name, trigger.Id);
    }

    /// <summary>
    /// 准备触发器实例。
    /// </summary>
    private static TriggerBase? ActivateTrigger(TriggerInfo? info, ref object? settings)
    {
        if (info == null)
        {
            return null;
        }

        var trigger = IAppHost.Host?.Services.GetKeyedService<TriggerBase>(info.Id);
        if (trigger == null)
        {
            return null;
        }

        if (info.SettingsControlType == null)
        {
            return trigger;
        }

        var baseType = info.SettingsControlType.BaseType;
        if (baseType?.GetGenericArguments().Length > 0)
        {
            var settingsType = baseType.GetGenericArguments().First();
            var settingsReal = settings ?? Activator.CreateInstance(settingsType);
            if (settingsReal is JsonElement json)
            {
                settingsReal = json.Deserialize(settingsType);
            }

            if (settingsReal?.GetType() != settingsType)
            {
                settingsReal = Activator.CreateInstance(settingsType);
            }

            settings = settingsReal;

            trigger.SettingsInternal = settingsReal;
        }

        return trigger;
    }

#endregion

    ObservableCollection<Workflow> _workflows = [];
    public ObservableCollection<Workflow> Workflows
    {
        get => _workflows;
        set
        {
            if (Equals(value, _workflows)) return;
            _workflows = value;
            OnPropertyChanged();
        }
    }

    IReadOnlyList<string> _configs = [];
    public IReadOnlyList<string> Configs
    {
        get => _configs;
        set
        {
            if (Equals(value, _configs)) return;
            _configs = value;
            OnPropertyChanged();
        }
    }

    DateTime LastActionRunTime { get; set; }

    /// <summary>
    /// 上一轮实际生效的时间点行动，用于跨零点时判断前一天遗漏的行动。
    /// </summary>
    List<TimeLayoutItem>? _lastTickActionTimeLayoutItems;
}