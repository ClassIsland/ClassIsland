using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Models.Ipc;
using ClassIsland.Shared.IPC;
using dotnetCampus.Ipc.Context;
using dotnetCampus.Ipc.Exceptions;
using dotnetCampus.Ipc.IpcRouteds.DirectRouteds;
using dotnetCampus.Ipc.Pipes;
using Microsoft.Extensions.Logging;

namespace ClassIsland.Services;

public class IpcService : IIpcService
{
    public ILogger<IpcService> Logger { get; }
    public IpcProvider IpcProvider { get; }
    public JsonIpcDirectRoutedProvider JsonRoutedProvider { get; }

    private List<IpcPeer> ConnectedPeers { get; } = [];
    private object ConnectedPeersLock { get; } = new();

    public IpcService(ILogger<IpcService> logger)
    {
        Logger = logger;
        IpcProvider = new IpcProvider(IpcClient.PipeName);
        IpcProvider.PeerConnected += IpcProviderOnPeerConnected;
        JsonRoutedProvider = new JsonIpcDirectRoutedProvider(IpcProvider);
    }

    private void IpcProviderOnPeerConnected(object? sender, PeerConnectedArgs e)
    {
        var peer = e.Peer;
        var ipcPeer = new IpcPeer(peer, new JsonIpcDirectRoutedClientProxy(peer));
        // 等待登记期间对等端就可能断开，先订阅并在同一把锁下确认状态。
        var disconnected = false;
        peer.PeerConnectionBroken += (_, _) =>
        {
            lock (ConnectedPeersLock)
            {
                disconnected = true;
                ConnectedPeers.Remove(ipcPeer);
            }
            Logger.LogInformation("对等端 {PeerName} 已断开。", peer.PeerName);
        };
        Logger.LogInformation("对等端 {PeerName} 已连接。", peer.PeerName);
        lock (ConnectedPeersLock)
        {
            if (!disconnected)
            {
                ConnectedPeers.Add(ipcPeer);
            }
        }
    }

    public Task BroadcastNotificationAsync(string id)
    {
        return BroadcastCoreAsync(id, client => client.NotifyAsync(id));
    }

    public Task BroadcastNotificationAsync<T>(string id, T obj) where T : class
    {
        return BroadcastCoreAsync(id, client => client.NotifyAsync(id, obj));
    }

    private async Task BroadcastCoreAsync(string id, Func<JsonIpcDirectRoutedClientProxy, Task> notify)
    {
        foreach (var peer in GetConnectedPeersSnapshot())
        {
            try
            {
                await notify(peer.JsonPeerProxy);
            }
            catch (Exception ex) when (ex is IpcPeerConnectionBrokenException or
                                       IpcRemoteException { InnerException: IOException or ObjectDisposedException })
            {
                // 断开事件可能早于订阅。只清理已确认断开的实例，避免误删同名的新连接。
                if (ex is IpcPeerConnectionBrokenException)
                {
                    lock (ConnectedPeersLock)
                    {
                        ConnectedPeers.Remove(peer);
                    }
                }
                Logger.LogWarning(ex, "向对等端 {PeerName} 广播 {NotificationId} 时发生连接错误。", peer.PeerProxy.PeerName, id);
            }
        }
    }

    private IpcPeer[] GetConnectedPeersSnapshot()
    {
        // 对等端可在异步发送期间连接或断开，不能跨 await 枚举共享集合。
        lock (ConnectedPeersLock)
        {
            return ConnectedPeers.ToArray();
        }
    }
}
