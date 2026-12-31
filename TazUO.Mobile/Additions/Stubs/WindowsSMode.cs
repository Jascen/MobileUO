// MobileUO: the Windows registry call is source-generated on desktop. Phones never reach it.

namespace System.Runtime.InteropServices
{
    internal enum StringMarshalling { Custom, Utf8, Utf16 }

    [AttributeUsage(AttributeTargets.Method, Inherited = false)]
    internal sealed class LibraryImportAttribute : Attribute
    {
        public LibraryImportAttribute(string libraryName) { }
        public string EntryPoint { get; set; }
        public StringMarshalling StringMarshalling { get; set; }
        public bool SetLastError { get; set; }
    }
}

namespace ClassicUO.Utility.Platforms
{
    public static partial class WindowsSMode
    {
        private const int ERROR_NOT_SUPPORTED = 50;

        private static partial int RegGetValueW(System.IntPtr hkey, string subKey, string valueName, uint flags, System.IntPtr type, out uint data, ref uint dataSize)
        {
            data = 0;
            return ERROR_NOT_SUPPORTED;
        }
    }
}
