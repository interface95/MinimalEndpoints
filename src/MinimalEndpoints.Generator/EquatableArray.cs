using System;
using System.Collections.Immutable;
using System.Linq;

namespace MinimalEndpoints.Generator;

/// <summary>
/// 按元素比较的数组。ImmutableArray 只比较引用，放进增量管线的模型会让缓存失效。
/// </summary>
internal readonly struct EquatableArray<T>(ImmutableArray<T> items) : IEquatable<EquatableArray<T>>
    where T : IEquatable<T>
{
    public ImmutableArray<T> Items => items.IsDefault ? ImmutableArray<T>.Empty : items;

    public bool Equals(EquatableArray<T> other)
    {
        return Items.SequenceEqual(other.Items);
    }

    public override bool Equals(object? obj)
    {
        return obj is EquatableArray<T> other && Equals(other);
    }

    public override int GetHashCode()
    {
        return Items.Aggregate(17, (hash, item) => unchecked((hash * 31) + item.GetHashCode()));
    }
}
