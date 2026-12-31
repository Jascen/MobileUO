// MobileUO: the few members TazUO uses from System.Collections.Immutable, a library Unity doesn't include.

using System.Collections.Generic;
using System.Linq;

namespace System.Collections.Immutable
{
    public readonly struct ImmutableArray<T> : IReadOnlyList<T>
    {
        public static readonly ImmutableArray<T> Empty = new ImmutableArray<T>(Array.Empty<T>());

        private readonly T[] _items;

        internal ImmutableArray(T[] items) => _items = items;

        private T[] Items => _items ?? Array.Empty<T>();
        public int Length => Items.Length;
        public bool IsEmpty => Items.Length == 0;
        public T this[int index] => Items[index];
        int IReadOnlyCollection<T>.Count => Items.Length;
        public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)Items).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => Items.GetEnumerator();
    }

    public static class ImmutableArray
    {
        public static ImmutableArray<T> ToImmutableArray<T>(this IEnumerable<T> items) => new ImmutableArray<T>(items.ToArray());
    }
}
