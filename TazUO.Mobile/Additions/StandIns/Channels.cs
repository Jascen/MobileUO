// MobileUO: the unbounded queue TazUO uses from System.Threading.Channels, a library Unity doesn't include.

using System.Collections.Generic;
using System.Threading.Tasks;

namespace System.Threading.Channels
{
    internal sealed class UnboundedChannelOptions
    {
        public bool SingleReader { get; set; }
        public bool SingleWriter { get; set; }
    }

    internal static class Channel
    {
        public static Channel<T> CreateUnbounded<T>(UnboundedChannelOptions options = null) => new Channel<T>();
    }

    internal sealed class Channel<T>
    {
        private readonly Queue<T> _items = new Queue<T>();
        private TaskCompletionSource<bool> _waiting;
        private bool _completed;

        internal Channel()
        {
            Reader = new ChannelReader<T>(this);
            Writer = new ChannelWriter<T>(this);
        }

        public ChannelReader<T> Reader { get; }
        public ChannelWriter<T> Writer { get; }

        internal bool TryWrite(T item)
        {
            TaskCompletionSource<bool> waiting;

            lock (_items)
            {
                if (_completed)
                    return false;

                _items.Enqueue(item);
                waiting = _waiting;
                _waiting = null;
            }

            waiting?.TrySetResult(true);
            return true;
        }

        internal bool TryComplete()
        {
            TaskCompletionSource<bool> waiting;

            lock (_items)
            {
                if (_completed)
                    return false;

                _completed = true;
                waiting = _waiting;
                _waiting = null;
            }

            waiting?.TrySetResult(false);
            return true;
        }

        internal bool TryRead(out T item)
        {
            lock (_items)
                return _items.TryDequeue(out item);
        }

        internal async ValueTask<bool> WaitToReadAsync(CancellationToken token)
        {
            Task<bool> task;

            lock (_items)
            {
                token.ThrowIfCancellationRequested();

                if (_items.Count > 0)
                    return true;

                if (_completed)
                    return false;

                _waiting ??= new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                task = _waiting.Task;
            }

            var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            using (token.Register(() => cancelled.TrySetCanceled(token)))
                return await await Task.WhenAny(task, cancelled.Task).ConfigureAwait(false);
        }
    }

    internal sealed class ChannelReader<T>
    {
        private readonly Channel<T> _channel;
        internal ChannelReader(Channel<T> channel) => _channel = channel;
        public bool TryRead(out T item) => _channel.TryRead(out item);
        public ValueTask<bool> WaitToReadAsync(CancellationToken token = default) => _channel.WaitToReadAsync(token);
    }

    internal sealed class ChannelWriter<T>
    {
        private readonly Channel<T> _channel;
        internal ChannelWriter(Channel<T> channel) => _channel = channel;
        public bool TryWrite(T item) => _channel.TryWrite(item);
        public bool TryComplete() => _channel.TryComplete();
        public void Complete() => _channel.TryComplete();
    }
}
