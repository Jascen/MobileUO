// MobileUO: TazUO keeps user files beside its executable. On phones that folder is read-only, so
// these types hide System's versions inside the ClassicUO namespaces and return a writable folder.

namespace ClassicUO
{
    public static class AppPaths
    {
        /// <summary>Set by Unity at startup, before any TazUO code runs.</summary>
        public static string WritableRoot { get; set; }

        internal static string Require() =>
            string.IsNullOrEmpty(WritableRoot)
                ? throw new System.InvalidOperationException("Set ClassicUO.AppPaths.WritableRoot before using TazUO.")
                : WritableRoot;
    }

    internal static class AppContext
    {
        public static string BaseDirectory => AppPaths.Require();
    }
}

namespace ClassicUO.IO
{
    internal static class AppDomain
    {
        internal static class CurrentDomain
        {
            public static string BaseDirectory => AppPaths.Require();
        }
    }
}
