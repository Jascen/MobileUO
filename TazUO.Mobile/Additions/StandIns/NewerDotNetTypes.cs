// MobileUO: small types from newer .NET versions that TazUO names.

namespace System
{
    /// <summary>From .NET 10: an event handler with a typed sender.</summary>
    public delegate void EventHandler<TSender, TEventArgs>(TSender sender, TEventArgs e);
}

namespace System.Runtime.InteropServices
{
    /// <summary>Lets native hosts call in; Unity never does.</summary>
    [AttributeUsage(AttributeTargets.Method, Inherited = false)]
    public sealed class UnmanagedCallersOnlyAttribute : Attribute
    {
        public Type[] CallConvs;
        public string EntryPoint;
    }
}

namespace System.Runtime.InteropServices
{
    internal static class NativeMemory
    {
        public static unsafe void* AllocZeroed(nuint size)
        {
            void* memory = (void*)Marshal.AllocHGlobal((int)size);
            new Span<byte>(memory, (int)size).Clear();
            return memory;
        }
    }
}

namespace System.Reflection.Metadata
{
    /// <summary>TazUO's Pathfinder imports this namespace without using it.</summary>
    internal static class Unused { }
}
