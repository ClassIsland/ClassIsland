using Avalonia.Xaml.Interactions.DragAndDrop;

namespace ClassIsland.Core.Behaviors;

/// <summary>
/// <see cref="ManagedContextDropBehavior"/> 的安全版本，在行为被 Detach 时也会退订对 <see cref="ManagedDragDropService"/> 的订阅。
/// </summary>
/// <remarks>
/// Xaml.Behaviors 的 StyledElementBehavior.Detach() 只调用 OnDetaching()，不会调用 OnDetachedFromVisualTree()。
/// Avalonia 在控件脱离逻辑树时会清空样式，使 Interaction.Behaviors 属性被重置并触发 BehaviorCollection.Detach()，
/// 此时 ManagedContextDropBehavior 对静态单例 ManagedDragDropService 的事件订阅（DragStarted/DragMoved/DragEnded）
/// 不会被解除，静态单例因此永久持有行为对象，并经由行为的逻辑父级钉住已移除的控件树（#2080 布局切换内存泄漏）。
/// 这里在 OnDetaching() 中补调一次退订逻辑。
/// </remarks>
public class SafeManagedContextDropBehavior : ManagedContextDropBehavior
{
    /// <inheritdoc />
    protected override void OnDetaching()
    {
        base.OnDetaching();
        base.OnDetachedFromVisualTree();
    }
}
