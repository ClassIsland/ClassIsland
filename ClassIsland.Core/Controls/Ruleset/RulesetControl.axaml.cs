using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Models.Ruleset;
using ClassIsland.Shared;
using ClassIsland.Shared.Helpers;
using CommunityToolkit.Mvvm.Input;

namespace ClassIsland.Core.Controls.Ruleset;

/// <summary>
/// RulesetControl.xaml 的交互逻辑
/// </summary>
public partial class RulesetControl : UserControl
{
    public static readonly StyledProperty<Models.Ruleset.Ruleset> RulesetProperty = AvaloniaProperty.Register<RulesetControl, Models.Ruleset.Ruleset>(
        nameof(Ruleset));

    public Models.Ruleset.Ruleset Ruleset
    {
        get => GetValue(RulesetProperty);
        set => SetValue(RulesetProperty, value);
    }

    public static readonly StyledProperty<bool> ShowTitleProperty = AvaloniaProperty.Register<RulesetControl, bool>(
        nameof(ShowTitle));

    public bool ShowTitle
    {
        get => GetValue(ShowTitleProperty);
        set => SetValue(ShowTitleProperty, value);
    }

    private readonly List<INotifyPropertyChanged> _subscribedItems = [];
    private readonly List<INotifyCollectionChanged> _subscribedCollections = [];

    static RulesetControl()
    {
        RulesetProperty.Changed.AddClassHandler<RulesetControl>((control, _) => control.UpdateSubscriptions());
    }

    /// <inheritdoc />
    public RulesetControl()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        UpdateSubscriptions();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ClearSubscriptions();
    }

    private void UpdateSubscriptions()
    {
        ClearSubscriptions();
        if (Ruleset == null)
        {
            return;
        }

        SubscribeItem(Ruleset);
        if (Ruleset.Groups == null)
        {
            return;
        }

        SubscribeCollection(Ruleset.Groups);
        foreach (var group in Ruleset.Groups)
        {
            SubscribeItem(group);
            if (group.Rules == null)
            {
                continue;
            }

            SubscribeCollection(group.Rules);
            foreach (var rule in group.Rules)
            {
                SubscribeItem(rule);
            }
        }
    }

    private void ClearSubscriptions()
    {
        foreach (var item in _subscribedItems)
        {
            item.PropertyChanged -= SubscriptionOnPropertyChanged;
        }

        foreach (var collection in _subscribedCollections)
        {
            collection.CollectionChanged -= SubscriptionOnCollectionChanged;
        }

        _subscribedItems.Clear();
        _subscribedCollections.Clear();
    }

    private void SubscribeItem(INotifyPropertyChanged item)
    {
        if (_subscribedItems.Contains(item))
        {
            return;
        }

        _subscribedItems.Add(item);
        item.PropertyChanged += SubscriptionOnPropertyChanged;
        if (item is Rule { Settings: INotifyPropertyChanged settings })
        {
            SubscribeItem(settings);
        }
    }

    private void SubscribeCollection(INotifyCollectionChanged collection)
    {
        _subscribedCollections.Add(collection);
        collection.CollectionChanged += SubscriptionOnCollectionChanged;
    }

    private void SubscriptionOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // 状态是规则判定过程写入的派生值，重新判定会再次触发它，需避免自我循环。
        if (e.PropertyName == nameof(Models.Ruleset.Ruleset.State))
        {
            return;
        }

        // 规则集合或设置对象可能被替换，先重新挂钩再通知判定。
        UpdateSubscriptions();
        NotifyStatusChanged();
    }

    private void SubscriptionOnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        UpdateSubscriptions();
        NotifyStatusChanged();
    }

    private void NotifyStatusChanged()
    {
        IAppHost.GetService<IRulesetService>().NotifyStatusChanged();
    }

    private void ButtonAddRule_OnClick(object sender, RoutedEventArgs e)
    {
        Ruleset.Groups.Add(new RuleGroup());
    }

    [RelayCommand]
    private void AddRule(RuleGroup group)
    {
        group.Rules.Add(new Rule());
    }

    [RelayCommand]
    private void RemoveRule(Rule rule)
    {
        foreach (var group in Ruleset.Groups)
        {
            group.Rules.Remove(rule);
        }
    }

    [RelayCommand]
    private void RemoveGroup(RuleGroup group)
    {
        Ruleset.Groups.Remove(group);
    }

    [RelayCommand]
    private void DuplicateGroup(RuleGroup group)
    {
        Ruleset.Groups.Add(ConfigureFileHelper.CopyObject(group));
    }

    private void ScrollViewerRulesetActions_OnPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (sender is not ScrollViewer viewer) return;

        var before = viewer.Offset.X;
        if (e.Delta.X > 0 || e.Delta.Y > 0)
        {
            viewer.PageLeft();
        }
        else
        {
            viewer.PageRight();
        }

        if (viewer.Offset.X != before)
        {
            e.Handled = true;
        }
    }

    private void Control_OnLoaded(object? sender, RoutedEventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (MainListBox.Scroll != null) 
                MainListBox.Scroll.Offset = new Vector(0, 0);
        });
    }
}