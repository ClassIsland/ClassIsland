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
    private Crontab? _crontab;

    private CancellationTokenSource? _stopCancellationTokenSource;

    ILogger<CronTrigger> Logger { get; } = App.GetService<ILogger<CronTrigger>>();
    IExactTimeService ExactTimeService { get; } = App.GetService<IExactTimeService>();

    public override void Loaded()
    {
        Settings.PropertyChanged += SettingsOnPropertyChanged;
        _stopCancellationTokenSource = new CancellationTokenSource();
        LoadCron();
    }

    private async Task CronWorker(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var crontab = _crontab;
            if (crontab == null)
            {
                // 没有可用的表达式时不能让出 CPU，否则这里会变成死循环
                await Task.Delay(1000, cancellationToken);
                continue;
            }

            var now = ExactTimeService.GetCurrentLocalDateTime();
            await Task.Delay(crontab.GetSleepTimeSpan(now), cancellationToken);
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            Dispatcher.UIThread.Invoke(Trigger);
        }
    }

    private void SettingsOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        LoadCron();
    }

    private void LoadCron()
    {
        if (_stopCancellationTokenSource?.IsCancellationRequested == false)
        {
            _stopCancellationTokenSource.Cancel();
        }

        try
        {
            _crontab = Crontab.Parse(Settings.CronExpression);

            var now = ExactTimeService.GetCurrentLocalDateTime();
            Logger.LogInformation("cron 表达式解析成功，下次触发时间：{}", _crontab.GetNextOccurrence(now).ToLongTimeString());
            // 每个 worker 持有自己的取消令牌，避免旧 worker 读到被替换后的新令牌而与新 worker 并存
            var cancellationTokenSource = new CancellationTokenSource();
            _stopCancellationTokenSource = cancellationTokenSource;
            var token = cancellationTokenSource.Token;
            // StartNew 返回的是 Task<Task>，必须 Unwrap 才能让内层异常被观察到
            Task.Factory.StartNew(() => CronWorker(token), TaskCreationOptions.LongRunning).Unwrap();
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