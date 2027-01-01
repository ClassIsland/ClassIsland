using System.Collections.ObjectModel;
using System.ComponentModel;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Models.Components;

namespace ClassIsland.Core.Abstractions.Services;

/// <summary>
/// 组件服务。
/// </summary>
public interface IComponentsService : INotifyPropertyChanged
{
    /// <summary>
    /// 当前显示的所有组件
    /// </summary>
    public ComponentProfile CurrentComponents { get; set; }

    /// <summary>
    /// 获取组件实例
    /// </summary>
    /// <param name="settings"></param>
    /// <param name="isSettings"></param>
    /// <returns></returns>
    public ComponentBase? GetComponent(ComponentSettings settings, bool isSettings);

    /// <summary>
    /// 保存组件配置
    /// </summary>
    public void SaveConfig();

    /// <summary>
    /// 可用的组件配置文件
    /// </summary>
    public IReadOnlyList<string> ComponentConfigs { get; set; }

    /// <summary>
    /// 重新加载组件配置文件列表。
    /// </summary>
    public void RefreshConfigs();
    
    /// <summary>
    /// 当前是否处于集控模式。
    /// </summary>
    public bool IsManagementMode { get; }

    /// <summary>
    /// 隐藏指定组件。隐藏仅在本次运行期间生效，不会修改组件配置，也不影响按规则隐藏。
    /// </summary>
    /// <param name="settings">要隐藏的组件。</param>
    public void HideComponent(ComponentSettings settings);

    /// <summary>
    /// 取消因调用 <see cref="HideComponent"/> 而产生的隐藏。
    /// </summary>
    /// <param name="settings">要重新显示的组件。</param>
    public void ShowComponent(ComponentSettings settings);

    /// <summary>
    /// 判断指定组件是否被隐藏。
    /// </summary>
    /// <param name="settings">要检查的组件。</param>
    /// <returns>组件是否因调用 <see cref="HideComponent"/> 而处于隐藏状态。</returns>
    public bool IsComponentHiddenByPlugin(ComponentSettings settings);

    /// <summary>
    /// 组件被隐藏或重新显示时触发。
    /// </summary>
    public event EventHandler? ComponentVisibilityOverrideChanged;

    internal Task LoadManagementConfig();
}