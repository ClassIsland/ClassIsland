using ClassIsland.Platforms.Abstraction.Services;

namespace ClassIsland.iOS.Services.Notifications;

/// <summary>
/// 决定共享提醒队列是否由 iOS 系统通知消费。
/// </summary>
internal static class IosNotificationQueueRoutingPolicy
{
    public static bool ShouldConsumeInSystemQueue(IMainWindowOverlayService overlayService)
    {
        ArgumentNullException.ThrowIfNull(overlayService);
        // 画中画与提醒行共用队列，系统消费者不能提前完成它们的票据。
        // 独立 HUD 进程有自己的队列，主进程仍须处理系统通知。
        return !overlayService.IsSupported ||
               !overlayService.IsEnabled ||
               overlayService.IsRenderedOutOfProcess;
    }
}
