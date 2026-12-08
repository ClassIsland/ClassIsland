using System.Device.Location;
using ClassIsland.Platforms.Abstraction.Models;
using ClassIsland.Platforms.Abstraction.Services;

namespace ClassIsland.Platform.Windows.Services;

public class LocationService : ILocationService
{

    public async Task<LocationCoordinate> GetLocationAsync()
    {
        using var watcher = new GeoCoordinateWatcher();
        try
        {
            var cancel = new CancellationTokenSource();
            cancel.CancelAfter(TimeSpan.FromSeconds(10));
            await Task.Run(() =>
            {
                watcher.TryStart(false, TimeSpan.FromSeconds(10));
                // 不要使用空循环忙等：会占满一个 CPU 核心
                while (watcher.Status != GeoPositionStatus.Ready && !cancel.IsCancellationRequested)
                {
                    Thread.Sleep(100);
                }
            }, cancel.Token);
            // 定位不可用时 Position 会抛出 InvalidOperationException，这里显式转换为可读的错误
            if (watcher.Status != GeoPositionStatus.Ready)
            {
                throw new InvalidOperationException("获取的位置信息无效，可能是定位服务未开启或系统不支持");
            }
            var coord = watcher.Position.Location;
            var locationCoordinate = new LocationCoordinate()
            {
                Longitude = coord.Longitude,
                Latitude = coord.Latitude
            };
            if (double.IsNaN(locationCoordinate.Latitude) || double.IsNaN(locationCoordinate.Longitude))
            {
                throw new InvalidOperationException("获取的位置信息无效，可能是定位服务未开启或系统不支持");
            }
            return locationCoordinate;
        }
        finally
        {
            watcher.Stop();
        }
    }
}