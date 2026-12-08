using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
// ReSharper disable UsageOfDefaultStructEquality

namespace ClassIsland.Core.ComponentModels;

/// <summary>
/// 可同步字典与列表的数据类型，用于将字典绑定到前端数据上。
/// </summary>
public class SyncDictionaryList<TKey, TValue> : INotifyPropertyChanged where TKey : notnull
{
    private readonly IDictionary<TKey, TValue> _dictionary;
    private readonly Func<TKey> _newKey;
    private bool _isProcessing = false;

    /// <summary>
    /// 公开的用于进行绑定的列表。
    /// </summary>
    public ObservableCollection<KeyValuePair<TKey, TValue>> List { get; } = [];
    
    /// <summary>
    /// 要向列表中添加的默认值。此默认值不会同步回字典。
    /// </summary>
    public KeyValuePair<TKey, TValue>? DefaultValue { get; } 
    
    /// <summary>
    /// 初始化一个 <see cref="SyncDictionaryList{TKey,TValue}"/> 对象。
    /// </summary>
    public SyncDictionaryList(IDictionary<TKey, TValue> dictionary, Func<TKey> newKey, KeyValuePair<TKey, TValue>? defaultValue=null)
    {
        _dictionary = dictionary;
        _newKey = newKey;
        DefaultValue = defaultValue;

        if (DefaultValue != null)
        {
            List.Add(DefaultValue.Value);
        }
        foreach (var v in _dictionary)
        {
            List.Add(v);
        }

        List.CollectionChanged += ListOnCollectionChanged;
        if (_dictionary is INotifyCollectionChanged notifyCollectionChanged)
        {
            notifyCollectionChanged.CollectionChanged += DictionaryOnCollectionChanged;
        }
    }

    private void DictionaryOnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_isProcessing)
        {
            return;
        }
        try
        {
            _isProcessing = true;
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    if (e.NewItems == null)
                    {
                        break;
                    }
                    foreach (var i in e.NewItems.OfType<KeyValuePair<TKey, TValue>>())
                    {
                        List.Add(i);
                    }
                    break;
                case NotifyCollectionChangedAction.Remove:
                    if (e.OldItems == null)
                    {
                        break;
                    }
                    foreach (var i in e.OldItems.OfType<KeyValuePair<TKey, TValue>>())
                    {
                        foreach (var k in List.Where(k => k.Key.Equals(i.Key)))
                        {
                            List.Remove(k);
                            break;
                        }
                    }
                    break;
                case NotifyCollectionChangedAction.Replace:
                case NotifyCollectionChangedAction.Move:
                case NotifyCollectionChangedAction.Reset:
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }
        finally
        {
            _isProcessing = false;
        }    
    }

    private void ListOnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_isProcessing)
        {
            return;
        }

        try
        {
            _isProcessing = true;
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    if (e.NewItems == null)
                    {
                        break;
                    }
                    foreach (var i in e.NewItems)
                    {
                        if (DefaultValue != null && Equals(i, DefaultValue.Value))
                        {
                            continue;
                        }
                        // e.NewItems 是非泛型 IList，元素是装箱的 KeyValuePair，
                        // 不能直接强转为 TValue，否则在 TValue 为类类型时会抛出 InvalidCastException
                        if (i is not KeyValuePair<TKey, TValue> kvp)
                        {
                            continue;
                        }
                        _dictionary[_newKey()] = kvp.Value;
                    }
                    break;
                case NotifyCollectionChangedAction.Remove:
                    if (e.OldItems == null)
                    {
                        break;
                    }
                    foreach (var i in e.OldItems)
                    {
                        if (DefaultValue != null && Equals(i, DefaultValue.Value))
                        {
                            continue;
                        }
                        // 按键匹配删除：拿值去和装箱的 KeyValuePair 比较几乎恒为 false，
                        // 会导致从列表中删除的项无法同步到字典
                        if (i is not KeyValuePair<TKey, TValue> kvp)
                        {
                            continue;
                        }
                        if (_dictionary.Remove(kvp.Key))
                        {
                            continue;
                        }

                        // 通过列表新增的项在字典中使用的是生成的键，这里按值回退匹配
                        foreach (var k in _dictionary.Where(k => k.Value?.Equals(kvp.Value) ?? false))
                        {
                            _dictionary.Remove(k.Key);
                            break;
                        }
                    }

                    break;
                case NotifyCollectionChangedAction.Replace:
                case NotifyCollectionChangedAction.Move:
                case NotifyCollectionChangedAction.Reset:
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }
        finally
        {
            _isProcessing = false;
        }
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    protected bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }
}