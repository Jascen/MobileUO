// MobileUO: stand-ins for .NET collections that Unity's .NET Standard 2.1 lacks.
// Only the members TazUO uses are provided.

using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace System.Collections.Generic
{
    /// <summary>Binary min-heap with the same dequeue contract as .NET's PriorityQueue.</summary>
    public class PriorityQueue<TElement, TPriority>
    {
        private readonly List<(TElement Element, TPriority Priority)> _nodes = new();
        private readonly IComparer<TPriority> _comparer;

        public PriorityQueue() : this(null) { }
        public PriorityQueue(IComparer<TPriority> comparer) => _comparer = comparer ?? Comparer<TPriority>.Default;

        public int Count => _nodes.Count;

        public void Clear() => _nodes.Clear();

        public void Enqueue(TElement element, TPriority priority)
        {
            _nodes.Add((element, priority));
            int i = _nodes.Count - 1;

            while (i > 0)
            {
                int parent = (i - 1) / 2;

                if (_comparer.Compare(_nodes[parent].Priority, priority) <= 0)
                    break;

                _nodes[i] = _nodes[parent];
                i = parent;
            }

            _nodes[i] = (element, priority);
        }

        public TElement Dequeue() =>
            TryDequeue(out TElement element, out _) ? element : throw new InvalidOperationException("Queue empty.");

        public TElement Peek() =>
            _nodes.Count > 0 ? _nodes[0].Element : throw new InvalidOperationException("Queue empty.");

        public bool TryPeek(out TElement element, out TPriority priority)
        {
            if (_nodes.Count == 0)
            {
                element = default;
                priority = default;
                return false;
            }

            (element, priority) = _nodes[0];
            return true;
        }

        public bool TryDequeue(out TElement element, out TPriority priority)
        {
            if (!TryPeek(out element, out priority))
                return false;

            int last = _nodes.Count - 1;
            (TElement Element, TPriority Priority) moved = _nodes[last];
            _nodes.RemoveAt(last);

            if (last > 0)
            {
                int i = 0;

                while (true)
                {
                    int child = 2 * i + 1;

                    if (child >= last)
                        break;

                    if (child + 1 < last && _comparer.Compare(_nodes[child + 1].Priority, _nodes[child].Priority) < 0)
                        child++;

                    if (_comparer.Compare(moved.Priority, _nodes[child].Priority) <= 0)
                        break;

                    _nodes[i] = _nodes[child];
                    i = child;
                }

                _nodes[i] = moved;
            }

            return true;
        }
    }
}

namespace System.Collections.Frozen
{
    /// <summary>Read-only wrapper; same behaviour as .NET's version without its lookup tuning.</summary>
    public sealed class FrozenDictionary<TKey, TValue> : IReadOnlyDictionary<TKey, TValue>
    {
        private readonly Dictionary<TKey, TValue> _inner;

        internal FrozenDictionary(Dictionary<TKey, TValue> inner) => _inner = inner;

        public TValue this[TKey key] => _inner[key];
        public int Count => _inner.Count;
        public Dictionary<TKey, TValue>.KeyCollection Keys => _inner.Keys;
        public Dictionary<TKey, TValue>.ValueCollection Values => _inner.Values;
        IEnumerable<TKey> IReadOnlyDictionary<TKey, TValue>.Keys => _inner.Keys;
        IEnumerable<TValue> IReadOnlyDictionary<TKey, TValue>.Values => _inner.Values;

        public bool ContainsKey(TKey key) => _inner.ContainsKey(key);
        public bool TryGetValue(TKey key, out TValue value) => _inner.TryGetValue(key, out value);
        public Dictionary<TKey, TValue>.Enumerator GetEnumerator() => _inner.GetEnumerator();
        IEnumerator<KeyValuePair<TKey, TValue>> IEnumerable<KeyValuePair<TKey, TValue>>.GetEnumerator() => _inner.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => _inner.GetEnumerator();
    }

    public sealed class FrozenSet<T> : IReadOnlyCollection<T>
    {
        private readonly HashSet<T> _inner;

        internal FrozenSet(HashSet<T> inner) => _inner = inner;

        public int Count => _inner.Count;

        public bool Contains(T item) => _inner.Contains(item);
        public HashSet<T>.Enumerator GetEnumerator() => _inner.GetEnumerator();
        IEnumerator<T> IEnumerable<T>.GetEnumerator() => _inner.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => _inner.GetEnumerator();
    }

    public static class FrozenCollectionExtensions
    {
        public static FrozenDictionary<TKey, TValue> ToFrozenDictionary<TKey, TValue>(this IEnumerable<KeyValuePair<TKey, TValue>> source, IEqualityComparer<TKey> comparer = null)
        {
            var copy = new Dictionary<TKey, TValue>(comparer);

            foreach (KeyValuePair<TKey, TValue> pair in source)
                copy[pair.Key] = pair.Value;

            return new FrozenDictionary<TKey, TValue>(copy);
        }

        public static FrozenDictionary<TKey, TValue> ToFrozenDictionary<TKey, TValue>(this IEnumerable<TValue> source, Func<TValue, TKey> keySelector, IEqualityComparer<TKey> comparer = null)
        {
            var pairs = new List<KeyValuePair<TKey, TValue>>();

            foreach (TValue value in source)
                pairs.Add(new KeyValuePair<TKey, TValue>(keySelector(value), value));

            return pairs.ToFrozenDictionary(comparer);
        }

        public static FrozenSet<T> ToFrozenSet<T>(this IEnumerable<T> source, IEqualityComparer<T> comparer = null) =>
            new(new HashSet<T>(source, comparer));
    }
}

namespace System.Runtime.InteropServices
{
    public static class CollectionsMarshal
    {
        // Matches the field order of List<T> in Mono and IL2CPP. AsSpan checks the size field before trusting it.
        private sealed class ListLayout<T>
        {
            public T[] Items;
            public int Size;
        }

        public static Span<T> AsSpan<T>(List<T> list)
        {
            if (list == null || list.Count == 0)
                return default;

            ListLayout<T> layout = Unsafe.As<ListLayout<T>>(list);

            if (layout.Size != list.Count)
                throw new PlatformNotSupportedException("List<T> has an unexpected memory layout.");

            return new Span<T>(layout.Items, 0, layout.Size);
        }
    }
}
