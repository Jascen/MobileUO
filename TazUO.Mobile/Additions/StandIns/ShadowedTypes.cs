// MobileUO: types in TazUO's own namespace that hide the .NET ones of the same name. TazUO's files pick
// these up without being edited. (AppPaths.cs does the same for file locations.)

using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace ClassicUO
{
    /// <summary>
    /// Adds newer members of System.Environment, and stops TazUO from ending the process: phone apps
    /// don't quit themselves, so Exit unwinds to the host, which decides what to show.
    /// </summary>
    internal static class Environment
    {
        private static readonly double TicksToMilliseconds = 1000.0 / Stopwatch.Frequency;

        public static string NewLine => System.Environment.NewLine;
        public static int TickCount => System.Environment.TickCount;
        public static long TickCount64 => (long)(Stopwatch.GetTimestamp() * TicksToMilliseconds);
        public static int ProcessorCount => System.Environment.ProcessorCount;
        public static int CurrentManagedThreadId => System.Environment.CurrentManagedThreadId;
        public static string StackTrace => System.Environment.StackTrace;
        public static string MachineName => System.Environment.MachineName;
        public static string UserName => System.Environment.UserName;
        public static OperatingSystem OSVersion => System.Environment.OSVersion;
        public static Version Version => System.Environment.Version;
        public static bool Is64BitProcess => System.Environment.Is64BitProcess;
        public static bool Is64BitOperatingSystem => System.Environment.Is64BitOperatingSystem;
        public static bool HasShutdownStarted => System.Environment.HasShutdownStarted;

        // iOS tells .NET neither of these, for TazUO's profiler. This is what Unity took from the system, and CpuUsage is
        // the time spent in TazUO's frames.
        public static long WorkingSet => UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() + UnityEngine.Profiling.Profiler.GetMonoHeapSizeLong();

        public static string CurrentDirectory
        {
            get => System.Environment.CurrentDirectory;
            set => System.Environment.CurrentDirectory = value;
        }

        public static int ProcessId
        {
            get
            {
                using Process current = Process.GetCurrentProcess();
                return current.Id;
            }
        }

        public static string GetEnvironmentVariable(string name) => System.Environment.GetEnvironmentVariable(name);
        public static void SetEnvironmentVariable(string name, string value) => System.Environment.SetEnvironmentVariable(name, value);
        public static string GetFolderPath(System.Environment.SpecialFolder folder) => System.Environment.GetFolderPath(folder);
        public static string[] GetCommandLineArgs() => System.Environment.GetCommandLineArgs();

        public static void Exit(int code) => throw new TazUOExitException(code);

        public readonly struct ProcessCpuUsage
        {
            internal ProcessCpuUsage(TimeSpan total) => TotalTime = total;
            public TimeSpan TotalTime { get; }
        }

        /// <summary>Runs during TazUO's frames.</summary>
        internal static readonly Stopwatch Busy = new Stopwatch();

        public static ProcessCpuUsage CpuUsage => new ProcessCpuUsage(Busy.Elapsed);

        public static class SpecialFolder
        {
            public const System.Environment.SpecialFolder ApplicationData = System.Environment.SpecialFolder.ApplicationData;
            public const System.Environment.SpecialFolder CommonApplicationData = System.Environment.SpecialFolder.CommonApplicationData;
            public const System.Environment.SpecialFolder LocalApplicationData = System.Environment.SpecialFolder.LocalApplicationData;
            public const System.Environment.SpecialFolder UserProfile = System.Environment.SpecialFolder.UserProfile;
            public const System.Environment.SpecialFolder Personal = System.Environment.SpecialFolder.Personal;
            public const System.Environment.SpecialFolder MyDocuments = System.Environment.SpecialFolder.MyDocuments;
            public const System.Environment.SpecialFolder Desktop = System.Environment.SpecialFolder.Desktop;
            public const System.Environment.SpecialFolder DesktopDirectory = System.Environment.SpecialFolder.DesktopDirectory;
        }
    }

    /// <summary>TazUO asked to quit.</summary>
    public sealed class TazUOExitException : Exception
    {
        public TazUOExitException(int code) : base($"TazUO asked to close (code {code}).") => Code = code;
        public int Code { get; }
    }

    /// <summary>
    /// .NET 5 added TrimEntries. Unity's own Split throws on it, so TazUO's calls go to the methods below.
    /// </summary>
    [Flags]
    public enum StringSplitOptions
    {
        None = 0,
        RemoveEmptyEntries = 1,
        TrimEntries = 2
    }

    internal static class SplitMethods
    {
        public static string[] Split(this string text, char separator, StringSplitOptions options) =>
            Finish(text, text.Split(separator, Basic(options)), options, int.MaxValue);

        public static string[] Split(this string text, string separator, StringSplitOptions options) =>
            Finish(text, text.Split(separator, Basic(options)), options, int.MaxValue);

        public static string[] Split(this string text, char[] separators, StringSplitOptions options) =>
            Finish(text, text.Split(separators, Basic(options)), options, int.MaxValue);

        public static string[] Split(this string text, string[] separators, StringSplitOptions options) =>
            Finish(text, text.Split(separators, Basic(options)), options, int.MaxValue);

        // Trimming can empty an entry, so those can only be removed afterwards
        private static System.StringSplitOptions Basic(StringSplitOptions options) =>
            (System.StringSplitOptions)(options & StringSplitOptions.RemoveEmptyEntries);

        private static string[] Finish(string text, string[] parts, StringSplitOptions options, int count)
        {
            if ((options & StringSplitOptions.TrimEntries) == 0)
                return parts;

            var kept = new List<string>(parts.Length);

            foreach (string part in parts)
            {
                string trimmed = part.Trim();

                if (trimmed.Length > 0 || (options & StringSplitOptions.RemoveEmptyEntries) == 0)
                    kept.Add(trimmed);
            }

            return kept.ToArray();
        }
    }
}

namespace ClassicUO
{
    /// <summary>
    /// TazUO locks its settings files against a second running copy with a named system mutex, which iOS and
    /// Android builds don't support. A phone runs one copy, so the lock only has to hold inside the app.
    /// </summary>
    internal sealed class Mutex : IDisposable
    {
        private static readonly Dictionary<string, object> Locks = new Dictionary<string, object>();
        private readonly object _lock;

        public Mutex(bool initiallyOwned, string name)
        {
            lock (Locks)
            {
                if (!Locks.TryGetValue(name, out _lock))
                    Locks[name] = _lock = new object();
            }

            if (initiallyOwned)
                System.Threading.Monitor.Enter(_lock);
        }

        public bool WaitOne(TimeSpan timeout) => System.Threading.Monitor.TryEnter(_lock, timeout);
        public void ReleaseMutex() => System.Threading.Monitor.Exit(_lock);
        public void Dispose() { }
    }
}

namespace ClassicUO.Game.Processes
{
    /// <summary>.NET 7 added the TimeSpan constructor.</summary>
    internal sealed class Timer : System.Timers.Timer
    {
        public Timer(TimeSpan interval) : base(interval.TotalMilliseconds) { }
    }
}

namespace ClassicUO.Game.Managers.EnhancedMap
{
    /// <summary>
    /// When nothing has arrived within the time to wait, Unity's socket says "would block" where .NET says "timed out".
    /// The EnhancedMap client takes the first for a lost connection, so it would drop every connection after half a second.
    /// </summary>
    internal sealed class Socket : System.Net.Sockets.Socket
    {
        public Socket(System.Net.Sockets.AddressFamily family, System.Net.Sockets.SocketType type, System.Net.Sockets.ProtocolType protocol)
            : base(family, type, protocol)
        {
        }

        public new int Receive(byte[] buffer)
        {
            try
            {
                return base.Receive(buffer);
            }
            catch (System.Net.Sockets.SocketException e) when (e.SocketErrorCode == System.Net.Sockets.SocketError.WouldBlock)
            {
                throw new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.TimedOut);
            }
        }
    }
}

namespace ClassicUO.Utility
{
    /// <summary>A phone can't start programs, but iOS can show one of the app's folders in its Files app.</summary>
    internal static class Process
    {
        public static System.Diagnostics.Process Start(string program, string arguments) => System.Diagnostics.Process.Start(program, arguments);

        public static System.Diagnostics.Process Start(ProcessStartInfo info)
        {
            if (UnityEngine.Application.platform != UnityEngine.RuntimePlatform.IPhonePlayer || !System.IO.Directory.Exists(info.FileName))
                return System.Diagnostics.Process.Start(info);

            UnityEngine.Application.OpenURL("shareddocuments://" + Uri.EscapeUriString(System.IO.Path.GetFullPath(info.FileName)));
            return null;
        }
    }
}
