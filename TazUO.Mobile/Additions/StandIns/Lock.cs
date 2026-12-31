// MobileUO: stand-in for .NET 9's System.Threading.Lock. The compiler turns lock(x) on this type
// into EnterScope()/Dispose(), so both must keep these exact shapes.

namespace System.Threading
{
    public sealed class Lock
    {
        private readonly object _gate = new();

        public bool IsHeldByCurrentThread => Monitor.IsEntered(_gate);

        public void Enter() => Monitor.Enter(_gate);
        public bool TryEnter() => Monitor.TryEnter(_gate);
        public void Exit() => Monitor.Exit(_gate);

        public Scope EnterScope()
        {
            Monitor.Enter(_gate);
            return new Scope(this);
        }

        public ref struct Scope
        {
            private Lock _owner;

            internal Scope(Lock owner) => _owner = owner;

            public void Dispose()
            {
                Lock owner = _owner;

                if (owner == null)
                    return;

                _owner = null;
                owner.Exit();
            }
        }
    }
}
