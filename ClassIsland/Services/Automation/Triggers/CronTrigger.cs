using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Automation;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Attributes;
using ClassIsland.Models.Automation.Triggers;
using Microsoft.Extensions.Logging;
using TimeCrontab;

namespace ClassIsland.Services.Automation.Triggers;

[TriggerInfo("classisland.cron", "cron", "\ue125")]
public class CronTrigger : TriggerBase<CronTriggerSettings>
{
    // 正常计时误差允许的宽限，超过这个时间视为睡眠/时钟跳变造成的过期触发
    private static readonly TimeSpan TriggerTolerance = TimeSpan.FromSeconds(15);

    // 最长分段等待时间，保证系统恢复或时钟变化后能尽快按墙钟重新检查
    private static readonly TimeSpan MaxPollInterval = TimeSpan.FromSeconds(10);

    private CancellationTokenSource? _stopCancellationTokenSource;

    ILogger<CronTrigger> Logger { get; } = App.GetService<ILogger<CronTrigger>>();
    IExactTimeService ExactTimeService { get; } = App.GetService<IExactTimeService>();

    public override void Loaded()
    {
        Settings.PropertyChanged += SettingsOnPropertyChanged;
        LoadCron();
    }

    private async Task CronWorker(Crontab crontab, CancellationToken cancellationToken)
    {
        try
        {
            var now = ExactTimeService.GetCurrentLocalDateTime();
            var next = GetNextOccurrence(crontab, now);

            while (!cancellationToken.IsCancellationRequested)
            {
                now = ExactTimeService.GetCurrentLocalDateTime();

                if (now >= next)
                {
                    var lateBy = now - next;

                    if (lateBy <= TriggerTolerance)
                    {
                        if (!cancellationToken.IsCancellationRequested)
                        {
                            Dispatcher.UIThread.Post(Trigger);
                        }
                    }
                    else
                    {
                        Logger.LogWarning(
                            "cron 触发时间 {Expected} 已错过（当前 {Now}，延迟 {Late}），已跳过",
                            next, now, lateBy);
                    }

                    next = GetNextOccurrence(crontab, now);
                    Logger.LogInformation("cron 下次触发时间：{}", next.ToLongTimeString());
                    continue;
                }

                var remaining = next - now;
                var delay = remaining < MaxPollInterval ? remaining : MaxPollInterval;

                if (delay < TimeSpan.FromMilliseconds(50))
                {
                    delay = TimeSpan.FromMilliseconds(50);
                }

                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // 设置变更或触发器卸载时正常退出
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "cron 触发器运行出错");
        }
    }

    private static DateTime GetNextOccurrence(Crontab crontab, DateTime after)
    {
        var next = crontab.GetNextOccurrence(after);
        if (next <= after)
        {
            next = crontab.GetNextOccurrence(after.AddMilliseconds(1));
        }
        return next;
    }

    private void SettingsOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        LoadCron();
    }

    private void LoadCron()
    {
        _stopCancellationTokenSource?.Cancel();

        try
        {
            var crontab = Crontab.Parse(Settings.CronExpression);
            var now = ExactTimeService.GetCurrentLocalDateTime();

            Logger.LogInformation(
                "cron 表达式解析成功，下次触发时间：{}",
                GetNextOccurrence(crontab, now).ToLongTimeString());

            var cts = new CancellationTokenSource();
            _stopCancellationTokenSource = cts;

            _ = Task.Run(() => CronWorker(crontab, cts.Token));
        }
        catch (TimeCrontabException ex)
        {
            Logger.LogWarning(ex, "cron 表达式解析失败：");
        }
    }

    public override void UnLoaded()
    {
        Settings.PropertyChanged -= SettingsOnPropertyChanged;
        _stopCancellationTokenSource?.Cancel();
    }
}
