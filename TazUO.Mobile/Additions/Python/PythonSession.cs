// MobileUO: one running script. Each has a Python interpreter of its own, with its own lock, so scripts run side by side
// and one that hangs can't hold up another. TazUO works the same way, with an IronPython engine for each script.
//
// Rules that keep this safe:
// - Python's objects are only touched while holding the interpreter's lock. It is let go of around every call into
//   TazUO, because those wait for the game's main thread.
// - No C# exception may pass through Python's own code, so every function Python can call catches all of them.
// - What Python calls must be a static method with MonoPInvokeCallback, because IL2CPP can't make code at run time.

using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using AOT;
using ClassicUO.Utility.Logging;
using static ClassicUO.LegionScripting.CPython.PythonLibrary;

namespace ClassicUO.LegionScripting.CPython
{
    /// <summary>An error in a script. Its text is what Python itself would print.</summary>
    public sealed class PythonException : Exception
    {
        internal readonly PythonValue Error;
        public string Traceback { get; }

        internal PythonException(string message, string traceback, PythonValue error = null) : base(message)
        {
            Traceback = traceback;
            Error = error;
        }
    }

    /// <summary>A Python object held by C#, such as the function to call when a button is pressed.</summary>
    internal sealed class PythonValue
    {
        public readonly PythonSession Session;
        public readonly int Id;
        public readonly bool IsCallable;
        public readonly string Name; // a function's

        public PythonValue(PythonSession session, int id, bool isCallable, string name)
        {
            Name = name;
            Session = session;
            Id = id;
            IsCallable = isCallable;
        }

        ~PythonValue() => Session.Unused.Enqueue(Id);
    }

    internal sealed unsafe class PythonSession
    {
        private const int PoliteStopMs = 250, FirmStopMs = 1000; // together less than TazUO waits before it gives up on a script
        private const ulong LongFlag = 1UL << 24, ListFlag = 1UL << 25, TupleFlag = 1UL << 26, TextFlag = 1UL << 28, DictFlag = 1UL << 29;
        private const int OwnLock = 2;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr Function(IntPtr self, IntPtr* arguments, IntPtr count);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Tracer(IntPtr self, IntPtr frame, int what, IntPtr argument);

        private delegate IntPtr Body(PythonSession session, IntPtr* arguments);

        // Kept for good, or the garbage collector would take them from under Python
        private static readonly Dictionary<string, Function> Functions = new Dictionary<string, Function>
        {
            ["_net_describe"] = NetDescribe, ["_net_get"] = NetGet, ["_net_set"] = NetSet, ["_net_call"] = NetCall,
            ["_net_release"] = NetRelease, ["_net_equals"] = NetEquals, ["_net_hash"] = NetHash, ["_net_text"] = NetText,
            ["_net_number"] = NetNumber, ["_net_print"] = NetPrint, ["_net_sleep"] = NetSleep, ["_net_static"] = NetStatic
        };
        private static readonly Dictionary<string, IntPtr> Definitions = new Dictionary<string, IntPtr>();
        private static readonly Tracer StopTracer = StopOnEveryLine;
        private static readonly IntPtr StopTracerPointer = Marshal.GetFunctionPointerForDelegate(StopTracer);

        [ThreadStatic] private static IntPtr _released; // this thread's Python state while it is in TazUO

        internal readonly ConcurrentQueue<int> Unused = new ConcurrentQueue<int>();

        private readonly LegionAPI _api;
        private readonly object _gate = new object();
        private readonly ManualResetEventSlim _ended = new ManualResetEventSlim();
        private GCHandle _self;
        private bool _alive; // under _gate
        private int _stopRequested;
        private IntPtr _interpreter, _selfNumber;
        private UIntPtr _threadId;

        // Python objects this session holds on to
        private readonly Dictionary<string, IntPtr> _bridge = new Dictionary<string, IntPtr>();
        private readonly Dictionary<int, IntPtr> _classes = new Dictionary<int, IntPtr>();
        private readonly Dictionary<int, IntPtr> _values = new Dictionary<int, IntPtr>();
        private int _lastValue;
        private IntPtr _none, _netObject, _floatType, _handleName, _functionName;

        // C# objects Python holds on to
        private object[] _objects = new object[256];
        private readonly Stack<int> _free = new Stack<int>();
        private int _used;

        private PythonSession(LegionAPI api) => _api = api;

        /// <summary>How many C# objects the script holds. For tests.</summary>
        internal int ObjectCount => _used - _free.Count;

        /// <summary>Runs a script to its end on the calling thread. Throws what TazUO expects: PythonException for the script's own errors, OperationCanceledException when it was stopped.</summary>
        public static void Run(string source, string file, IEnumerable<string> folders, LegionAPI api, Action<PythonSession> started)
        {
            int state = PyGILState_Ensure();
            IntPtr outer = PyThreadState_GetUnchecked();
            var session = new PythonSession(api);

            try
            {
                var config = new InterpreterConfig { AllowThreads = 1, AllowDaemonThreads = 1, CheckMultiInterpExtensions = 1, Gil = OwnLock };
                Status status = Py_NewInterpreterFromConfig(out IntPtr thread, ref config);

                if (thread == IntPtr.Zero)
                    throw new InvalidOperationException("Python couldn't start another script: " + Marshal.PtrToStringAnsi(status.Message));

                try
                {
                    session.Open();
                    started(session);

                    using (api.AbortToken.Register(session.Stop))
                        session.Execute(source, file, folders);
                }
                finally
                {
                    session.Close(thread);
                }
            }
            finally
            {
                if (PyThreadState_GetUnchecked() != outer)
                    PyThreadState_Swap(outer);

                PyGILState_Release(state);
            }
        }

        #region Start and end

        private void Open()
        {
            _interpreter = PyInterpreterState_Get();
            _threadId = PyThread_get_thread_ident();
            _alive = true;
            _self = GCHandle.Alloc(this);
            _selfNumber = PyLong_FromLongLong(GCHandle.ToIntPtr(_self).ToInt64());
            _none = Py_GetConstantBorrowed(0);
            _handleName = PyUnicode_InternFromString("_h");
            _functionName = PyUnicode_InternFromString("__name__");

            IntPtr module = PyImport_AddModuleRef("__tazuo__");
            IntPtr names = PyModule_GetDict(module);

            foreach (KeyValuePair<string, Function> function in Functions)
            {
                IntPtr made = Check(PyCFunction_NewEx(Define(function.Key, function.Value), _selfNumber, IntPtr.Zero));
                PyDict_SetItemString(names, function.Key, made);
                Py_DecRef(made);
            }

            IntPtr code = Check(Py_CompileString(Python.BridgeSource, "<tazuo>", 257));
            Py_DecRef(Check(PyEval_EvalCode(code, names, names)));
            Py_DecRef(code);

            foreach (string name in new[] { "ScriptStopped", "NetObject", "NetList", "_type", "_enum", "_run", "_join", "_describe_error" })
                Remember(name, PyDict_GetItemString(names, name));

            IntPtr builtins = PyImport_AddModuleRef("builtins");

            foreach (string name in new[] { "TypeError", "ValueError", "RuntimeError", "float" })
                Remember(name, PyDict_GetItemString(PyModule_GetDict(builtins), name));

            _systemExit = PyDict_GetItemString(PyModule_GetDict(builtins), "SystemExit");
            Py_DecRef(builtins);
            Py_DecRef(module);
            _netObject = _bridge["NetObject"];
            _floatType = _bridge["float"];
        }

        private void Remember(string name, IntPtr borrowed)
        {
            Py_IncRef(borrowed);
            _bridge[name] = borrowed;
        }

        private static IntPtr Define(string name, Function function)
        {
            lock (Definitions)
            {
                if (Definitions.TryGetValue(name, out IntPtr definition))
                    return definition;

                definition = Marshal.AllocHGlobal(4 * IntPtr.Size); // PyMethodDef: name, function, flags, documentation
                Marshal.WriteIntPtr(definition, 0, Marshal.StringToHGlobalAnsi(name));
                Marshal.WriteIntPtr(definition, IntPtr.Size, Marshal.GetFunctionPointerForDelegate(function));
                Marshal.WriteIntPtr(definition, 2 * IntPtr.Size, new IntPtr(0x80)); // METH_FASTCALL
                Marshal.WriteIntPtr(definition, 3 * IntPtr.Size, IntPtr.Zero);
                return Definitions[name] = definition;
            }
        }

        private void Execute(string source, string file, IEnumerable<string> folders)
        {
            IntPtr arguments = Tuple(source, file, folders.ToArray(), _api);
            IntPtr result = PyObject_CallObject(_bridge["_run"], arguments);
            Py_DecRef(arguments);

            if (result != IntPtr.Zero)
                Py_DecRef(result);
            else
                throw TakeError();
        }

        /// <summary>Ends the interpreter, after any threads the script started. One that won't end is left behind; it holds nothing the game or another script needs.</summary>
        private void Close(IntPtr thread)
        {
            while (Join(false) > 0 && _stopRequested == 0) { }

            var waited = Stopwatch.StartNew();
            int left = Join(true);

            if (left > 0)
            {
                PyEval_SetTraceAllThreads(StopTracerPointer, IntPtr.Zero);

                while ((left = Join(true)) > 0 && waited.ElapsedMilliseconds < FirmStopMs) { }
            }

            // Whoever is stopping this script needs Python's lock to finish, so let go of it before waiting for them
            IntPtr mine = PyEval_SaveThread();
            Uninterrupted(() => Monitor.Enter(_gate));
            _alive = false;
            Monitor.Exit(_gate);
            _ended.Set();

            if (left > 0)
            {
                Log.Warn($"{left} thread(s) of a script didn't end. They were left behind.");
                return;
            }

            PyEval_RestoreThread(mine);
            PyEval_SetTrace(IntPtr.Zero, IntPtr.Zero);
            PyErr_Clear();

            foreach (IntPtr value in _bridge.Values.Concat(_classes.Values).Concat(_values.Values))
                Py_DecRef(value);

            _bridge.Clear();
            _classes.Clear();
            _values.Clear();
            Py_DecRef(_handleName);
            Py_DecRef(_functionName);
            Py_DecRef(_selfNumber);
            Py_EndInterpreter(thread);
            _self.Free();
            _objects = null;
        }

        private int Join(bool everything)
        {
            PyEval_SetTrace(IntPtr.Zero, IntPtr.Zero); // this thread has done its part
            IntPtr result = PyObject_CallOneArg(_bridge["_join"], Py_GetConstantBorrowed(everything ? 2u : 1u));

            if (result == IntPtr.Zero)
            {
                PyErr_Clear(); // the request to stop, arriving late
                return 1;
            }

            int left = (int)PyLong_AsLongLongAndOverflow(result, out _);
            Py_DecRef(result);
            return left;
        }

        // Thread.Interrupt, which is how TazUO stops a script, may still be waiting to go off
        private static void Uninterrupted(Action wait)
        {
            while (true)
            {
                try
                {
                    wait();
                    return;
                }
                catch (ThreadInterruptedException) { }
            }
        }

        #endregion

        #region Stopping

        /// <summary>
        /// Stops the script, also when it never waits. First it gets a moment to notice by itself, then an exception that
        /// it can clean up after, and last an exception on every line, which no "except" can hold back. Returns at once.
        /// </summary>
        public void Stop()
        {
            if (Interlocked.Exchange(ref _stopRequested, 1) == 0)
                new Thread(StopSteps) { IsBackground = true, Name = "Legion: stopping" }.Start();
        }

        private void StopSteps()
        {
            try
            {
                if (_ended.Wait(PoliteStopMs))
                    return;

                Interrupt(false);

                if (!_ended.Wait(FirmStopMs))
                    Interrupt(true);
            }
            catch (Exception e)
            {
                Log.Warn("Stopping a script failed: " + e);
            }
        }

        private void Interrupt(bool firmly)
        {
            lock (_gate) // keeps the interpreter from ending meanwhile
            {
                if (!_alive)
                    return;

                IntPtr thread = PyThreadState_New(_interpreter);
                PyEval_RestoreThread(thread); // waits while the script is inside one long built-in call

                if (firmly)
                    PyEval_SetTraceAllThreads(StopTracerPointer, IntPtr.Zero);

                PyThreadState_SetAsyncExc(_threadId, _bridge["ScriptStopped"]);
                PyThreadState_Clear(thread);
                PyThreadState_DeleteCurrent();
            }
        }

        [MonoPInvokeCallback(typeof(Tracer))]
        private static int StopOnEveryLine(IntPtr self, IntPtr frame, int what, IntPtr argument)
        {
            if (what != 0 && what != 2) // a call or a line
                return 0;

            PyErr_SetNone(_systemExit);
            return -1;
        }

        // Python ends a thread quietly on this one, and it is the same object in every interpreter
        private static IntPtr _systemExit;

        #endregion

        #region Functions for Python

        private static IntPtr Guard(IntPtr self, IntPtr* arguments, Body body)
        {
            PythonSession session = null;

            try
            {
                session = (PythonSession)GCHandle.FromIntPtr(new IntPtr(PyLong_AsLongLongAndOverflow(self, out _))).Target;

                while (session.Unused.TryDequeue(out int id))
                    if (session._values.Remove(id, out IntPtr value))
                        Py_DecRef(value);

                return body(session, arguments);
            }
            catch (Exception e)
            {
                session?.Raise(e);
                return IntPtr.Zero;
            }
        }

        private void Raise(Exception e)
        {
            while (e is TargetInvocationException && e.InnerException != null)
                e = e.InnerException;

            switch (e)
            {
                case PythonException { Error: { } error } when error.Session == this && _values.TryGetValue(error.Id, out IntPtr original):
                    Py_IncRef(original);
                    PyErr_SetRaisedException(original); // with its own traceback
                    return;
                case OperationCanceledException _:
                case ThreadInterruptedException _:
                case ThreadAbortException _:
                    PyErr_SetNone(_bridge["ScriptStopped"]);
                    return;
            }

            string type = e is BadArgument ? "TypeError" : e is ArgumentException ? "ValueError" : "RuntimeError";
            IntPtr message = ToPython(type == "RuntimeError" ? $"{e.GetType().Name}: {e.Message}" : e.Message);
            PyErr_SetObject(_bridge[type], message);
            Py_DecRef(message);
        }

        private Exception TakeError()
        {
            IntPtr error = PyErr_GetRaisedException();

            if (error == IntPtr.Zero)
                return new InvalidOperationException("Python failed without saying why.");

            if (_stopRequested != 0 || PyType_IsSubtype(TypeOf(error), _bridge.TryGetValue("ScriptStopped", out IntPtr stopped) ? stopped : IntPtr.Zero) != 0)
            {
                Py_DecRef(error);
                return new OperationCanceledException();
            }

            string message = "Unknown error", traceback = message;

            if (_bridge.TryGetValue("_describe_error", out IntPtr describe))
            {
                IntPtr described = PyObject_CallOneArg(describe, error);

                if (described != IntPtr.Zero)
                {
                    message = Text(PyTuple_GetItem(described, IntPtr.Zero));
                    traceback = Text(PyTuple_GetItem(described, new IntPtr(1)));
                    Py_DecRef(described);
                }
                else
                {
                    PyErr_Clear();
                }
            }

            return new PythonException(message, traceback, Hold(error, true));
        }

        [MonoPInvokeCallback(typeof(Function))]
        private static IntPtr NetDescribe(IntPtr self, IntPtr* arguments, IntPtr count) => Guard(self, arguments, (s, a) =>
        {
            PythonMembers type = PythonMembers.Get(s.Int(a[0]));

            if (type.Type.IsEnum)
            {
                IntPtr values = PyDict_New();

                foreach (object value in Enum.GetValues(type.Type))
                {
                    IntPtr number = s.ToPython(Convert.ChangeType(value, Enum.GetUnderlyingType(type.Type)));
                    PyDict_SetItemString(values, value.ToString(), number);
                    Py_DecRef(number);
                }

                return s.Tuple(type.Type.Name, null, type.Type.IsDefined(typeof(FlagsAttribute), false), values);
            }

            IntPtr members = PyList_New(new IntPtr(type.Members.Count));

            for (int i = 0; i < type.Members.Count; i++)
            {
                PythonMembers.Entry m = type.Members[i];
                PyList_SetItem(members, new IntPtr(i), s.Tuple(m.Name, m.Kind, m.Id, m.Writable));
            }

            return s.Tuple(type.Type.Name, type.Base?.Id, null, members);
        });

        [MonoPInvokeCallback(typeof(Function))]
        private static IntPtr NetGet(IntPtr self, IntPtr* arguments, IntPtr count) => Guard(self, arguments, (s, a) =>
        {
            object target = s._objects[s.Int(a[0])];
            PythonMembers.Entry member = PythonMembers.GetEntry(s.Int(a[1]));

            if (member.Field != null)
                return s.ToPython(member.Field.GetValue(target));

            return s.ToPython(s.InTazUO(member.Getter, target, null));
        });

        [MonoPInvokeCallback(typeof(Function))]
        private static IntPtr NetSet(IntPtr self, IntPtr* arguments, IntPtr count) => Guard(self, arguments, (s, a) =>
        {
            object target = s._objects[s.Int(a[0])];
            PythonMembers.Entry member = PythonMembers.GetEntry(s.Int(a[1]));

            if (!s.TryConvert(a[2], member.ValueType, out object value))
                throw new BadArgument($"{member.Name} must be {Describe(member.ValueType)}, not {s.Describe(a[2])}");

            if (member.Field != null)
                member.Field.SetValue(target, value);
            else
                s.InTazUO(member.Setter, target, new[] { value });

            return s._none;
        });

        [MonoPInvokeCallback(typeof(Function))]
        private static IntPtr NetCall(IntPtr self, IntPtr* arguments, IntPtr count) => Guard(self, arguments, (s, a) =>
        {
            object target = s._objects[s.Int(a[0])];
            PythonMembers.Entry member = PythonMembers.GetEntry(s.Int(a[1]));
            string problem = null;

            foreach (PythonMembers.Overload overload in member.Overloads)
                if (s.TryBind(overload, a[2], a[3], out object[] values, out string why))
                    return s.ToPython(s.InTazUO(overload.Method, target, values));
                else
                    problem ??= why;

            throw new BadArgument($"{member.Name}() {(member.Overloads.Length > 1 ? "can't be called like this" : problem)}");
        });

        [MonoPInvokeCallback(typeof(Function))]
        private static IntPtr NetRelease(IntPtr self, IntPtr* arguments, IntPtr count) => Guard(self, arguments, (s, a) =>
        {
            int handle = s.Int(a[0]);
            s._objects[handle] = null;
            s._free.Push(handle);
            return s._none;
        });

        [MonoPInvokeCallback(typeof(Function))]
        private static IntPtr NetEquals(IntPtr self, IntPtr* arguments, IntPtr count) => Guard(self, arguments, (s, a) =>
            s.ToPython(Equals(s._objects[s.Int(a[0])], s.Target(a[1]))));

        [MonoPInvokeCallback(typeof(Function))]
        private static IntPtr NetHash(IntPtr self, IntPtr* arguments, IntPtr count) => Guard(self, arguments, (s, a) =>
            s.ToPython(s._objects[s.Int(a[0])].GetHashCode()));

        [MonoPInvokeCallback(typeof(Function))]
        private static IntPtr NetText(IntPtr self, IntPtr* arguments, IntPtr count) => Guard(self, arguments, (s, a) =>
        {
            object target = s._objects[s.Int(a[0])];
            return s.ToPython(s.Outside(() => target is ApiClasses.PyApiObject shown ? shown.__repr__() : target.ToString()));
        });

        [MonoPInvokeCallback(typeof(Function))]
        private static IntPtr NetNumber(IntPtr self, IntPtr* arguments, IntPtr count) => Guard(self, arguments, (s, a) =>
        {
            object target = s._objects[s.Int(a[0])];
            return s.ToPython(PythonMembers.Of(target.GetType()).ToNumber.Invoke(null, new[] { target }));
        });

        [MonoPInvokeCallback(typeof(Function))]
        private static IntPtr NetPrint(IntPtr self, IntPtr* arguments, IntPtr count) => Guard(self, arguments, (s, a) =>
        {
            Log.Info($"[{s._api.ScriptName}] {Text(a[0])}");
            return s._none;
        });

        // For a static class inside another, such as API.VisualEffects.Ids
        [MonoPInvokeCallback(typeof(Function))]
        private static IntPtr NetStatic(IntPtr self, IntPtr* arguments, IntPtr count) => Guard(self, arguments, (s, a) =>
        {
            PythonMembers type = PythonMembers.Get(s.Int(a[0]));
            return s.Wrap(type.Type, type);
        });

        [MonoPInvokeCallback(typeof(Function))]
        private static IntPtr NetSleep(IntPtr self, IntPtr* arguments, IntPtr count) => Guard(self, arguments, (s, a) =>
        {
            if (!s.TryConvert(a[0], typeof(double), out object seconds))
                throw new BadArgument("sleep() needs a number of seconds");

            s.Outside<object>(() =>
            {
                s._api.Pause((double)seconds);
                return null;
            });
            return s._none;
        });

        #endregion

        #region Calls

        // Lets go of Python's lock meanwhile. TazUO sends most calls to the main thread and waits for the next frame.
        private T Outside<T>(Func<T> work)
        {
            IntPtr before = _released;
            _released = PyEval_SaveThread();

            try
            {
                return work();
            }
            finally
            {
                IntPtr mine = _released;
                _released = before;
                PyEval_RestoreThread(mine);
            }
        }

        private object InTazUO(MethodInfo method, object target, object[] values) => Outside(() => method.Invoke(method.IsStatic ? null : target, values));

        private bool TryBind(PythonMembers.Overload overload, IntPtr positional, IntPtr named, out object[] values, out string problem)
        {
            ParameterInfo[] parameters = overload.Parameters;
            int given = PyTuple_Size(positional).ToInt32(), byName = PyDict_Size(named).ToInt32();
            values = new object[parameters.Length];
            problem = null;

            if (given > parameters.Length)
            {
                problem = $"takes {parameters.Length} argument(s), not {given}";
                return false;
            }

            for (int i = 0; i < parameters.Length; i++)
            {
                IntPtr value = i < given ? PyTuple_GetItem(positional, new IntPtr(i)) : byName > 0 ? PyDict_GetItemString(named, parameters[i].Name) : IntPtr.Zero;

                if (value == IntPtr.Zero)
                {
                    if (!parameters[i].HasDefaultValue)
                    {
                        problem = $"needs {parameters[i].Name}";
                        return false;
                    }

                    values[i] = overload.Defaults[i];
                    continue;
                }

                if (i >= given)
                    byName--;

                if (!TryConvert(value, parameters[i].ParameterType, out values[i]))
                {
                    problem = $"needs {Describe(parameters[i].ParameterType)} for {parameters[i].Name}, not {Describe(value)}";
                    return false;
                }
            }

            if (byName > 0)
                problem = "was given a name it doesn't know, or one twice";

            return byName == 0;
        }

        /// <summary>Calls a script's function. Only from inside a call the script made, such as API.ProcessCallbacks, on its own thread.</summary>
        public void Call(PythonValue function, object[] arguments)
        {
            IntPtr mine = _released;

            if (mine == IntPtr.Zero || _ended.IsSet)
                throw new InvalidOperationException("A script's function can only be called while the script waits for it.");

            PyEval_RestoreThread(mine);
            _released = IntPtr.Zero;

            try
            {
                if (!_values.TryGetValue(function.Id, out IntPtr callable))
                    return;

                IntPtr tuple = Tuple(arguments ?? Array.Empty<object>());
                IntPtr result = PyObject_CallObject(callable, tuple);
                Py_DecRef(tuple);

                if (result == IntPtr.Zero)
                    throw TakeError();

                Py_DecRef(result);
            }
            finally
            {
                _released = PyEval_SaveThread();
            }
        }

        #endregion

        #region Values

        private sealed class BadArgument : ArgumentException
        {
            public BadArgument(string message) : base(message) { }
        }

        private static IntPtr TypeOf(IntPtr value) => ((IntPtr*)value)[1];

        private IntPtr Check(IntPtr value) => value != IntPtr.Zero ? value : throw TakeError();

        private int Int(IntPtr value) => (int)PyLong_AsLongLongAndOverflow(value, out _);

        private static string Text(IntPtr value)
        {
            byte* text = PyUnicode_AsUTF8AndSize(value, out IntPtr size);

            if (text != null)
                return Encoding.UTF8.GetString(text, size.ToInt32());

            PyErr_Clear(); // half a surrogate pair
            return "?";
        }

        private object Target(IntPtr value)
        {
            if (PyType_IsSubtype(TypeOf(value), _netObject) == 0)
                return null;

            IntPtr handle = PyObject_GetAttr(value, _handleName);
            object found = _objects[Int(handle)];
            Py_DecRef(handle);
            return found;
        }

        private PythonValue Hold(IntPtr value, bool given)
        {
            if (!given)
                Py_IncRef(value);

            _values[++_lastValue] = value;
            bool callable = PyCallable_Check(value) != 0;
            return new PythonValue(this, _lastValue, callable, callable ? NameOf(value) : null);
        }

        private string NameOf(IntPtr function)
        {
            IntPtr name = PyObject_GetAttr(function, _functionName);

            if (name == IntPtr.Zero)
            {
                PyErr_Clear(); // functools.partial, for example
                return null;
            }

            string text = (PyType_GetFlags(TypeOf(name)) & TextFlag) != 0 ? Text(name) : null;
            Py_DecRef(name);
            return text == "<lambda>" ? null : text;
        }

        private IntPtr Tuple(params object[] values)
        {
            IntPtr tuple = PyTuple_New(new IntPtr(values.Length));

            for (int i = 0; i < values.Length; i++)
                PyTuple_SetItem(tuple, new IntPtr(i), values[i] is IntPtr ready ? ready : ToPython(values[i]));

            return tuple;
        }

        /// <summary>A new Python value for a C# one. Numbers, text and lists are copied, everything else stays in C#.</summary>
        private IntPtr ToPython(object value)
        {
            switch (value)
            {
                case null: return _none;
                case bool b: return PyBool_FromLong(new IntPtr(b ? 1 : 0));
                case string s:
                    int littleEndian = -1;
                    fixed (char* text = s)
                        return Check(PyUnicode_DecodeUTF16(text, new IntPtr(s.Length * 2), "surrogatepass", &littleEndian));
                case Enum e:
                    IntPtr pair = Tuple(PythonMembers.Of(e.GetType()).Id, Convert.ChangeType(e, Enum.GetUnderlyingType(e.GetType())));
                    IntPtr member = PyObject_CallObject(_bridge["_enum"], pair);
                    Py_DecRef(pair);
                    return Check(member);
                case double d: return PyFloat_FromDouble(d);
                case float f: return PyFloat_FromDouble(f);
                case ulong u: return PyLong_FromUnsignedLongLong(u);
                case int _:
                case uint _:
                case long _:
                case short _:
                case ushort _:
                case byte _:
                case sbyte _: return PyLong_FromLongLong(Convert.ToInt64(value));
                case char c: return ToPython(c.ToString());
                case PythonValue held:
                    if (held.Session != this || !_values.TryGetValue(held.Id, out IntPtr mine))
                        throw new BadArgument("This value belongs to another script. Scripts can share numbers, text, lists and dictionaries of those, and the game's objects.");

                    Py_IncRef(mine);
                    return mine;
                case IDictionary map:
                    IntPtr dictionary = PyDict_New();

                    foreach (DictionaryEntry entry in map)
                    {
                        IntPtr key = ToPython(entry.Key), item = ToPython(entry.Value);
                        PyDict_SetItem(dictionary, key, item);
                        Py_DecRef(key);
                        Py_DecRef(item);
                    }

                    return dictionary;
            }

            if (value is IList || value is ICollection && value.GetType().Name.StartsWith("ConcurrentQueue"))
            {
                object[] items = ((IEnumerable)value).Cast<object>().ToArray();
                IntPtr list = PyList_New(new IntPtr(items.Length));

                for (int i = 0; i < items.Length; i++)
                    PyList_SetItem(list, new IntPtr(i), ToPython(items[i]));

                IntPtr named = PyObject_CallOneArg(_bridge["NetList"], list);
                Py_DecRef(list);
                return Check(named);
            }

            return Wrap(value, PythonMembers.Of(value.GetType()));
        }

        private IntPtr Wrap(object value, PythonMembers type)
        {
            if (!_classes.TryGetValue(type.Id, out IntPtr made))
            {
                IntPtr id = PyLong_FromLongLong(type.Id);
                made = _classes[type.Id] = Check(PyObject_CallOneArg(_bridge["_type"], id));
                Py_DecRef(id);
            }

            if (!_free.TryPop(out int handle))
            {
                handle = _used++;

                if (handle == _objects.Length)
                    Array.Resize(ref _objects, handle * 2);
            }

            _objects[handle] = value;
            IntPtr number = PyLong_FromLongLong(handle);
            IntPtr wrapped = PyObject_CallOneArg(made, number);
            Py_DecRef(number);
            return Check(wrapped);
        }

        private bool TryConvert(IntPtr value, Type type, out object result)
        {
            result = null;
            Type bare = Nullable.GetUnderlyingType(type);

            if (value == _none)
                return !type.IsValueType || bare != null;

            type = bare ?? type;
            object target = Target(value);

            if (target != null)
            {
                if (type.IsInstanceOfType(target))
                {
                    result = target;
                    return true;
                }

                return PythonMembers.Of(target.GetType()).ToNumber is { } convert && TryNumber((uint)convert.Invoke(null, new[] { target }), type, out result);
            }

            if (type == typeof(object))
            {
                result = ToAny(value);
                return true;
            }

            ulong flags = PyType_GetFlags(TypeOf(value));

            if (type == typeof(string))
            {
                if ((flags & TextFlag) == 0)
                    return false;

                result = Text(value);
                return true;
            }

            if ((flags & LongFlag) != 0)
            {
                long number = PyLong_AsLongLongAndOverflow(value, out int overflow);
                return overflow == 0 && TryNumber(number, type, out result);
            }

            if (PyType_IsSubtype(TypeOf(value), _floatType) != 0)
            {
                double number = PyFloat_AsDouble(value);
                result = type == typeof(double) ? number : type == typeof(float) ? (object)(float)number : null;
                return result != null;
            }

            if (type == typeof(Action) && PyCallable_Check(value) != 0)
            {
                PythonValue function = Hold(value, false);
                result = new Action(() => Call(function, null));
                return true;
            }

            if (!typeof(IEnumerable).IsAssignableFrom(type) || (flags & TextFlag) != 0)
                return false;

            // An array will do for IList<T> and IEnumerable<T>, and IL2CPP has those for every T
            Type itemType = type.IsArray ? type.GetElementType() : type.IsGenericType ? type.GetGenericArguments()[0] : typeof(object);
            IntPtr items = PySequence_Tuple(value);

            if (items == IntPtr.Zero)
            {
                PyErr_Clear();
                return false;
            }

            try
            {
                int count = PyTuple_Size(items).ToInt32();
                Array array = Array.CreateInstance(itemType, count);

                for (int i = 0; i < count; i++)
                {
                    if (!TryConvert(PyTuple_GetItem(items, new IntPtr(i)), itemType, out object item))
                        return false;

                    array.SetValue(item, i);
                }

                result = array;
                return type.IsInstanceOfType(array);
            }
            finally
            {
                Py_DecRef(items);
            }
        }

        private static bool TryNumber(long number, Type type, out object result)
        {
            result = null;

            if (type.IsEnum)
            {
                result = Enum.ToObject(type, number);
                return true;
            }

            unchecked
            {
                switch (Type.GetTypeCode(type))
                {
                    case TypeCode.Boolean: result = number != 0; break;
                    case TypeCode.Byte: if (number == (byte)number) result = (byte)number; break;
                    case TypeCode.SByte: if (number == (sbyte)number) result = (sbyte)number; break;
                    case TypeCode.Int16: if (number == (short)number) result = (short)number; break;
                    case TypeCode.UInt16: if (number == (ushort)number) result = (ushort)number; break;
                    case TypeCode.Int32: if (number == (int)number) result = (int)number; break;
                    case TypeCode.UInt32: if (number == (uint)number) result = (uint)number; break;
                    case TypeCode.Int64: result = number; break;
                    case TypeCode.UInt64: if (number >= 0) result = (ulong)number; break;
                    case TypeCode.Single: result = (float)number; break;
                    case TypeCode.Double: result = (double)number; break;
                    case TypeCode.Object: if (type == typeof(object)) result = number == (int)number ? (object)(int)number : number == (uint)number ? (object)(uint)number : number; break;
                }
            }

            return result != null;
        }

        private object ToAny(IntPtr value)
        {
            if (value == _none)
                return null;

            if (value == Py_GetConstantBorrowed(1) || value == Py_GetConstantBorrowed(2))
                return value == Py_GetConstantBorrowed(2);

            if (Target(value) is { } target)
                return target;

            ulong flags = PyType_GetFlags(TypeOf(value));

            if ((flags & LongFlag) != 0 && PyLong_AsLongLongAndOverflow(value, out int overflow) is var number && overflow == 0 && TryNumber(number, typeof(object), out object any))
                return any;

            if (PyType_IsSubtype(TypeOf(value), _floatType) != 0)
                return PyFloat_AsDouble(value);

            if ((flags & TextFlag) != 0)
                return Text(value);

            if ((flags & (ListFlag | TupleFlag)) != 0 && TryConvert(value, typeof(object[]), out object items))
                return new List<object>((object[])items);

            if ((flags & DictFlag) != 0)
            {
                var map = new Dictionary<object, object>();
                IntPtr position = IntPtr.Zero;

                while (PyDict_Next(value, ref position, out IntPtr key, out IntPtr item) != 0)
                    map[ToAny(key) ?? DBNull.Value] = ToAny(item);

                return map;
            }

            return Hold(value, false);
        }

        private static string Describe(Type type)
        {
            type = Nullable.GetUnderlyingType(type) ?? type;

            if (type.IsEnum || type.IsPrimitive && type != typeof(bool) && type != typeof(double) && type != typeof(float))
                return type.IsEnum ? "a " + type.Name : Range(type);

            return type == typeof(bool) ? "True or False" : type == typeof(string) ? "text" : type.IsPrimitive ? "a number"
                : typeof(Delegate).IsAssignableFrom(type) ? "a function" : typeof(IEnumerable).IsAssignableFrom(type) ? "a list" : type.Name;
        }

        private static string Range(Type type)
        {
            bool signed = type == typeof(int) || type == typeof(short) || type == typeof(sbyte) || type == typeof(long);
            int bits = Marshal.SizeOf(type) * 8;
            return bits == 64 ? "a whole number" : $"a whole number from {(signed ? -(1L << (bits - 1)) : 0)} to {(1L << (signed ? bits - 1 : bits)) - 1}";
        }

        private string Describe(IntPtr value)
        {
            IntPtr text = PyObject_Str(value);

            if (text == IntPtr.Zero)
            {
                PyErr_Clear();
                return "that";
            }

            string shown = Text(text);
            Py_DecRef(text);
            return shown.Length > 40 ? shown.Substring(0, 40) + "..." : (PyType_GetFlags(TypeOf(value)) & TextFlag) != 0 ? $"'{shown}'" : shown;
        }

        #endregion
    }
}
