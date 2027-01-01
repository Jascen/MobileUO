// MobileUO: CPython in place of IronPython. These types hide IronPython's from TazUO's scripting code by having the same
// names in its own namespace, so none of its files has to be copied. They only have the members TazUO uses.

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using ClassicUO.LegionScripting.CPython;
using ClassicUO.Utility.Logging;
using global::IronPython.Runtime;
using Microsoft.Scripting;
using static ClassicUO.LegionScripting.CPython.PythonLibrary;

namespace ClassicUO.LegionScripting
{
    public static class Python
    {
        private static readonly object Starting = new object();
        private static bool _started;
        private static string _bridge;

        /// <summary>The folder with Python's standard library, set by Unity at startup. On Android it is known once unpacked.</summary>
        public static string Home { get; private set; }

        private static string _apk, _storage;

        /// <summary>On iOS, Python's files lie in the app as they are.</summary>
        public static void UseFolder(string home) => Home = home;

        /// <summary>On Android they are packed in the app's own file, and have to be unpacked into its private storage.</summary>
        public static void UseApk(string apk, string storage)
        {
            OnAndroid = true;
            _apk = apk;
            _storage = storage;
        }

        internal static string BridgeText
        {
            get
            {
                if (_bridge != null)
                    return _bridge;

                using var reader = new StreamReader(typeof(Python).Assembly.GetManifestResourceStream("TazUO.Python.Bridge.py"));
                return _bridge = reader.ReadToEnd();
            }
        }

        internal static byte[] BridgeSource => System.Text.Encoding.UTF8.GetBytes(BridgeText + "\0");

        public static ScriptEngine CreateEngine() => CreateEngine(null);

        public static ScriptEngine CreateEngine(IDictionary<string, object> options)
        {
            Start();
            return new ScriptEngine();
        }

        private static void Start()
        {
            lock (Starting)
            {
                if (_started)
                    return;

                if (OnAndroid)
                    Home ??= PythonFiles.Unpack(_apk, _storage); // not on the main thread: TazUO starts Python in the background

                if (Home == null || !Directory.Exists(Home))
                    throw new PlatformNotSupportedException("Python isn't part of this build.");

                IntPtr config = PyInitConfig_Create();

                try
                {
                    PyInitConfig_SetStr(config, "home", Home);

                    if (OnAndroid) // has Python's source, so keep what was compiled, but never beside the player's scripts
                        PyInitConfig_SetStr(config, "pycache_prefix", Path.Combine(Home, "cache"));

                    PyInitConfig_SetInt(config, "write_bytecode", OnAndroid ? 1 : 0); // an iOS app can't write in its own folder
                    PyInitConfig_SetInt(config, "install_signal_handlers", 0); // they are Unity's
                    PyInitConfig_SetInt(config, "site_import", 0); // looks for installed packages, which there are none of

                    if (Py_InitializeFromInitConfig(config) != 0)
                    {
                        PyInitConfig_GetError(config, out IntPtr message);
                        throw new InvalidOperationException("Python didn't start: " + Marshal.PtrToStringAnsi(message));
                    }
                }
                finally
                {
                    PyInitConfig_Free(config);
                }

                PyEval_SaveThread(); // the first interpreter runs nothing, it is only what the scripts' own ones need to exist
                _started = true;
            }
        }
    }

    public sealed class ScriptEngine
    {
        private readonly List<string> _folders = new List<string>();
        private readonly Dictionary<string, object> _builtins = new Dictionary<string, object>();
        private PythonSession _session;

        internal ScriptEngine() { }

        public ObjectOperations Operations { get; } = new ObjectOperations();
        public ScriptEngine Runtime => this;

        public ICollection<string> GetSearchPaths() => new List<string>(_folders);

        public void SetSearchPaths(ICollection<string> paths)
        {
            _folders.Clear();

            foreach (string path in paths)
                if (Path.GetFileName(path) != "iplib" && !_folders.Contains(path)) // IronPython's own standard library
                    _folders.Add(path);
        }

        public ScriptScope CreateScope() => new ScriptScope();

        /// <summary>TazUO puts its script API here, so that every module sees it.</summary>
        public ScriptEngine GetBuiltinModule() => this;

        public void SetVariable(string name, object value) => _builtins[name] = value;

        public ScriptSource CreateScriptSourceFromString(string source, string file, SourceCodeKind kind) => new ScriptSource(this, source, file);

        public T GetService<T>() where T : class => new ExceptionOperations() as T;

        public void Shutdown() => Volatile.Read(ref _session)?.Stop();

        internal void Run(string source, string file)
        {
            try
            {
                PythonSession.Run(source, file, _folders, (LegionAPI)_builtins["API"], session => Volatile.Write(ref _session, session));
            }
            finally
            {
                Volatile.Write(ref _session, null);
            }
        }
    }

    /// <summary>Each run gets a new one by itself, so there is nothing to keep.</summary>
    public sealed class ScriptScope { }

    public sealed class ScriptSource
    {
        private readonly ScriptEngine _engine;
        private readonly string _source, _file;

        internal ScriptSource(ScriptEngine engine, string source, string file)
        {
            _engine = engine;
            _source = source;
            _file = file;
        }

        public void Execute(ScriptScope scope) => _engine.Run(_source, _file);
    }

    public sealed class ObjectOperations
    {
        /// <summary>TazUO also sends its own timers through here, as delegates.</summary>
        public bool IsCallable(object value) => value is Action || value is PythonValue { IsCallable: true };

        public void Invoke(object function, params object[] arguments)
        {
            if (function is Action action)
                action();
            else
                ((PythonValue)function).Session.Call((PythonValue)function, arguments);
        }
    }

    public sealed class ExceptionOperations
    {
        public string FormatException(Exception error) => error is PythonException python ? python.Traceback : error.ToString();
    }
}

// The Constants window reads scripts with IronPython's parser, which runs no code. The engine around the parser finds its
// parts by name, and IL2CPP can't build all of them. The parser only asks it for the language's options, so it gets one that
// was never started, which holds just those.
namespace ClassicUO.LegionScripting.Analysis.Python
{
    internal sealed class ScriptEngine
    {
        internal readonly PythonContext Language = Hollow<PythonContext>();

        public ScriptEngine()
        {
            Set(Language, LanguageContext.Python);

            // A formatted string is parsed on its own, with this one
            var module = Hollow<ModuleContext>();
            var context = Hollow<CodeContext>();
            Set(module, Language);
            Set(context, module);
            const string Default = "_default";
            (typeof(DefaultContext).GetField(Default, BindingFlags.Static | BindingFlags.NonPublic)
                ?? throw new MissingFieldException(nameof(DefaultContext), Default)).SetValue(null, context);
        }

        private static T Hollow<T>() => (T)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(T));

        private static void Set<T>(object owner, T value)
        {
            foreach (FieldInfo field in owner.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
            {
                if (field.FieldType != typeof(T))
                    continue;

                field.SetValue(owner, value);
                return;
            }

            throw new MissingFieldException(owner.GetType().Name, typeof(T).Name);
        }

        public ScriptSource CreateScriptSourceFromString(string source, SourceCodeKind kind) => new ScriptSource { Unit = Language.CreateSnippet(source, kind) };
    }

    internal sealed class ScriptSource
    {
        internal SourceUnit Unit;
    }

    internal static class HostingHelpers
    {
        public static SourceUnit GetSourceUnit(ScriptSource source) => source.Unit;
        public static LanguageContext GetLanguageContext(ScriptEngine engine) => new LanguageContext();
    }

    // Nothing ever starts IronPython's own, so the build leaves its methods out
    internal sealed class LanguageContext
    {
        internal static readonly PythonOptions Python = new PythonOptions();

        public LanguageOptions Options => Python;
        public CompilerOptions GetCompilerOptions() => new global::IronPython.Compiler.PythonCompilerOptions();
    }
}

namespace ClassicUO.LegionScripting.Analysis.Python.IronPython.Hosting
{
    internal static class Python
    {
        public static ScriptEngine CreateEngine() => new ScriptEngine();
    }
}
