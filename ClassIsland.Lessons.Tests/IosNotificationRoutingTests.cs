using System.ComponentModel;
using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Models.Notification;
using ClassIsland.iOS.Services.Notifications;
using ClassIsland.Platforms.Abstraction.Services;
using ClassIsland.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ClassIsland.Lessons.Tests;

public sealed class IosNotificationRoutingTests
{
    [Fact]
    public void EnabledPip_ReceivesReminderInsteadOfSystemQueue()
    {
        using var fixture = new RoutingFixture();
        var request = fixture.ShowNotification();

        Assert.Same(request, Assert.Single(fixture.Island.Received).Request);
        Assert.Empty(fixture.SystemQueue.Received);
        Assert.False(request.CompletedToken.IsCancellationRequested);
        Assert.True(fixture.Host.IsNotificationsPlaying);
    }

    [Fact]
    public void BusyPip_KeepsFollowingReminderQueuedUntilIslandPullsIt()
    {
        using var fixture = new RoutingFixture();
        fixture.ShowNotification();
        var next = fixture.ShowNotification();

        Assert.Single(fixture.Island.Received);
        Assert.Empty(fixture.SystemQueue.Received);
        Assert.Single(fixture.Host.RequestQueue.UnorderedItems);
        Assert.False(next.CompletedToken.IsCancellationRequested);

        var pending = fixture.Host.PullNotificationRequests();
        fixture.Island.ReceiveNotifications(pending.ToArray());

        Assert.Same(next, Assert.Single(pending).Request);
        Assert.Equal(2, fixture.Island.Received.Count);
        Assert.Empty(fixture.Host.RequestQueue.UnorderedItems);
    }

    [Fact]
    public void StartingPip_KeepsReminderUntilIslandRegisters()
    {
        using var fixture = new RoutingFixture(registerIsland: false);
        var request = fixture.ShowNotification();

        Assert.Empty(fixture.SystemQueue.Received);
        Assert.Single(fixture.Host.RequestQueue.UnorderedItems);

        fixture.Host.RegisterNotificationConsumer(fixture.Island, -1);

        Assert.Same(request, Assert.Single(fixture.Island.Received).Request);
        Assert.Empty(fixture.Host.RequestQueue.UnorderedItems);
    }

    [Fact]
    public void EnabledPip_ReceivesTheWholeReminderChain()
    {
        using var fixture = new RoutingFixture();
        var first = new NotificationRequest();
        var second = new NotificationRequest();

        fixture.Host.ShowChainedNotifications([first, second], Guid.Empty, Guid.Empty);

        Assert.Collection(fixture.Island.Received,
            ticket => Assert.Same(first, ticket.Request),
            ticket => Assert.Same(second, ticket.Request));
        Assert.Empty(fixture.SystemQueue.Received);
        Assert.False(first.CompletedToken.IsCancellationRequested);
        Assert.False(second.CompletedToken.IsCancellationRequested);
    }

    [Fact]
    public void ClosingPip_ReturnsUnfinishedReminderToSystemQueue()
    {
        using var fixture = new RoutingFixture();
        var request = fixture.ShowNotification();
        var playing = Assert.Single(fixture.Island.Received);

        fixture.Overlay.IsEnabled = false;
        fixture.Host.UnregisterNotificationConsumer(fixture.Island);
        playing.Cancel();

        Assert.Same(request, Assert.Single(fixture.SystemQueue.Received).Request);
        Assert.True(request.CompletedToken.IsCancellationRequested);
        Assert.Empty(fixture.Host.RequestQueue.UnorderedItems);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public void WithoutInProcessOverlay_SystemQueueStillCompletesReminders(
        bool supported, bool enabled, bool outOfProcess)
    {
        using var fixture = new RoutingFixture(registerIsland: false);
        fixture.Overlay.IsSupported = supported;
        fixture.Overlay.IsEnabled = enabled;
        fixture.Overlay.IsRenderedOutOfProcess = outOfProcess;

        var request = fixture.ShowNotification();

        Assert.Same(request, Assert.Single(fixture.SystemQueue.Received).Request);
        Assert.True(request.CompletedToken.IsCancellationRequested);
        Assert.False(fixture.Host.IsNotificationsPlaying);
    }

    [Fact]
    public void Routing_RejectsMissingOverlayService()
    {
        Assert.Throws<ArgumentNullException>(() =>
            IosNotificationQueueRoutingPolicy.ShouldConsumeInSystemQueue(null!));
    }

    private sealed class RoutingFixture : IDisposable
    {
        private readonly TestNotificationWorker _worker = new();

        public TestOverlayService Overlay { get; } = new();
        public NotificationHostService Host { get; }
        public TestConsumer Island { get; }
        public TestConsumer SystemQueue { get; }

        public RoutingFixture(bool registerIsland = true)
        {
            var settings = new SettingsService(NullLogger<SettingsService>.Instance, null!);
            Host = new NotificationHostService(settings, NullLogger<NotificationHostService>.Instance, _worker);
            Island = new TestConsumer(() => Overlay.IsEnabled);
            SystemQueue = new TestConsumer(
                () => IosNotificationQueueRoutingPolicy.ShouldConsumeInSystemQueue(Overlay),
                completeImmediately: true);
            // 复现 iOS 的实际注册顺序和优先级，系统消费者先注册且优先级最高。
            Host.RegisterNotificationConsumer(SystemQueue, int.MinValue);
            if (registerIsland)
            {
                Host.RegisterNotificationConsumer(Island, -1);
            }
        }

        public NotificationRequest ShowNotification()
        {
            var request = new NotificationRequest();
            Host.ShowNotification(request, Guid.Empty, Guid.Empty, true, false);
            return request;
        }

        public void Dispose()
        {
            foreach (var request in _worker.Tickets.Select(ticket => ticket.Request).Distinct())
            {
                request.CompletedTokenSource.Cancel();
                request.CompletedTokenSource.Dispose();
                request.CancellationTokenSource.Dispose();
            }
            foreach (var ticket in _worker.Tickets)
            {
                ticket.CancellationTokenSource.Dispose();
            }
        }
    }

    private sealed class TestConsumer(Func<bool> accepts, bool completeImmediately = false) : INotificationConsumer
    {
        public List<NotificationPlayingTicket> Received { get; } = [];
        public int QueuedNotificationCount => 0;
        public bool AcceptsNotificationRequests => accepts() && (completeImmediately || Received.Count == 0);

        public void ReceiveNotifications(IReadOnlyList<NotificationPlayingTicket> notificationRequests)
        {
            Received.AddRange(notificationRequests);
            if (completeImmediately)
            {
                foreach (var ticket in notificationRequests)
                {
                    ticket.Request.CompletedTokenSource.Cancel();
                }
            }
        }
    }

    private sealed class TestNotificationWorker : INotificationWorkerService
    {
        public List<NotificationPlayingTicket> Tickets { get; } = [];

        NotificationPlayingTicket INotificationWorkerService.CreateTicket(NotificationRequest request)
        {
            var stopped = new TaskCompletionSource();
            stopped.SetResult();
            var ticket = new NotificationPlayingTicket
            {
                Request = request,
                Settings = request.RequestNotificationSettings,
                CancellationTokenSource = new CancellationTokenSource(),
                CancellationCompletedCompletionSource = stopped,
                ProcessMask = () => Task.CompletedTask,
                ProcessOverlay = () => Task.CompletedTask,
                TryPlayNotificationEffect = _ => { }
            };
            Tickets.Add(ticket);
            return ticket;
        }
    }

    private sealed class TestOverlayService : IMainWindowOverlayService
    {
        public bool IsSupported { get; set; } = true;
        public bool IsEnabled { get; set; } = true;
        public bool IsRenderedOutOfProcess { get; set; }
        public event PropertyChangedEventHandler? PropertyChanged { add { } remove { } }
    }
}
