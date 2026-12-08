using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Models.Ipc;
using ClassIsland.Shared.IPC;
using dotnetCampus.Ipc.Context;
using dotnetCampus.Ipc.IpcRouteds.DirectRouteds;
using dotnetCampus.Ipc.Pipes;
using Microsoft.Extensions.Logging;

namespace ClassIsland.Services;

public class IpcService : IIpcService
{
    public ILogger<IpcService> Logger { get; }
    public IpcProvider IpcProvider { get; }
    public JsonIpcDirectRoutedProvider JsonRoutedProvider { get; }

    // 对等端列表会在 IPC 线程中被修改，同时可能在 UI 线程被枚举，使用锁保证线程安全
    private readonly List<IpcPeer?> _connectedPeers = [];

    public IpcService(ILogger<IpcService> logger)
    {
        Logger = logger;
        IpcProvider = new IpcProvider(IpcClient.PipeName);
        IpcProvider.PeerConnected += IpcProviderOnPeerConnected;
        JsonRoutedProvider = new JsonIpcDirectRoutedProvider(IpcProvider);
    }

    private async void IpcProviderOnPeerConnected(object? sender, PeerConnectedArgs e)
    {
        try
        {
            Logger.LogInformation("对等端 {} 已连接。", e.Peer.PeerName);
            var jsonPeer = await JsonRoutedProvider.GetAndConnectClientAsync(e.Peer.PeerName);
            var ipcPeer = new IpcPeer(e.Peer, jsonPeer);
            lock (_connectedPeers)
            {
                _connectedPeers.Add(ipcPeer);
            }

            e.Peer.PeerConnectionBroken += (o, args) =>
            {
                lock (_connectedPeers)
                {
                    _connectedPeers.Remove(ipcPeer);
                }

                Logger.LogInformation("对等端 {} 已断开。", e.Peer.PeerName);
            };
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "处理对等端连接失败。");
        }
    }

    /// <summary>
    /// 获取当前已连接的对等端快照，避免枚举期间集合被修改。
    /// </summary>
    private List<IpcPeer?> GetConnectedPeersSnapshot()
    {
        lock (_connectedPeers)
        {
            _connectedPeers.Remove(null);
            return [.._connectedPeers];
        }
    }

    public async Task BroadcastNotificationAsync(string id)
    {
        foreach (var i in GetConnectedPeersSnapshot())
        {
            try
            {
                if (i?.JsonPeerProxy != null)
                    await i.JsonPeerProxy.NotifyAsync(id);
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "广播通知 {} 失败。", id);
            }
        }
    }

    public async Task BroadcastNotificationAsync<T>(string id, T obj) where T : class
    {
        foreach (var i in GetConnectedPeersSnapshot())
        {
            try
            {
                if (i?.JsonPeerProxy != null)
                    await i.JsonPeerProxy.NotifyAsync(id, obj);
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "广播通知 {} 失败。", id);
            }
        }
    }
}