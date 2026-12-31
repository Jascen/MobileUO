// MobileUO: the parts of CPython's C API the scripts need. See DECISIONS.md, 69.

using System;
using System.Runtime.InteropServices;

namespace ClassicUO.LegionScripting.CPython
{
    internal static unsafe class PythonLibrary
    {
        private const string Lib = "@rpath/Python.framework/Python"; // iOS only for now

        [StructLayout(LayoutKind.Sequential)]
        public struct InterpreterConfig
        {
            public int UseMainObmalloc, AllowFork, AllowExec, AllowThreads, AllowDaemonThreads, CheckMultiInterpExtensions, Gil;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Status
        {
            public int Type;
            public IntPtr Function, Message;
            public int ExitCode;
        }

        // Starting. PyInitConfig hides PyConfig's layout, which changes with every Python version.
        [DllImport(Lib)] public static extern IntPtr PyInitConfig_Create();
        [DllImport(Lib)] public static extern void PyInitConfig_Free(IntPtr config);
        [DllImport(Lib)] public static extern int PyInitConfig_SetInt(IntPtr config, string name, long value);
        [DllImport(Lib)] public static extern int PyInitConfig_SetStr(IntPtr config, string name, string value);
        [DllImport(Lib)] public static extern int PyInitConfig_GetError(IntPtr config, out IntPtr message);
        [DllImport(Lib)] public static extern int Py_InitializeFromInitConfig(IntPtr config);

        // Threads and interpreters
        [DllImport(Lib)] public static extern int PyGILState_Ensure();
        [DllImport(Lib)] public static extern void PyGILState_Release(int state);
        [DllImport(Lib)] public static extern IntPtr PyEval_SaveThread();
        [DllImport(Lib)] public static extern void PyEval_RestoreThread(IntPtr thread);
        [DllImport(Lib)] public static extern IntPtr PyThreadState_GetUnchecked();
        [DllImport(Lib)] public static extern IntPtr PyThreadState_Swap(IntPtr thread);
        [DllImport(Lib)] public static extern IntPtr PyThreadState_New(IntPtr interpreter);
        [DllImport(Lib)] public static extern void PyThreadState_Clear(IntPtr thread);
        [DllImport(Lib)] public static extern void PyThreadState_DeleteCurrent();
        [DllImport(Lib)] public static extern int PyThreadState_SetAsyncExc(UIntPtr threadId, IntPtr exception);
        [DllImport(Lib)] public static extern UIntPtr PyThread_get_thread_ident();
        [DllImport(Lib)] public static extern IntPtr PyInterpreterState_Get();
        [DllImport(Lib)] public static extern Status Py_NewInterpreterFromConfig(out IntPtr thread, ref InterpreterConfig config);
        [DllImport(Lib)] public static extern void Py_EndInterpreter(IntPtr thread);
        [DllImport(Lib)] public static extern void PyEval_SetTrace(IntPtr function, IntPtr argument);
        [DllImport(Lib)] public static extern void PyEval_SetTraceAllThreads(IntPtr function, IntPtr argument);

        // Running
        [DllImport(Lib)] public static extern IntPtr Py_CompileString(byte[] source, string file, int start);
        [DllImport(Lib)] public static extern IntPtr PyEval_EvalCode(IntPtr code, IntPtr globals, IntPtr locals);
        [DllImport(Lib)] public static extern IntPtr PyImport_AddModuleRef(string name);
        [DllImport(Lib)] public static extern IntPtr PyModule_GetDict(IntPtr module);
        [DllImport(Lib)] public static extern IntPtr PyCFunction_NewEx(IntPtr definition, IntPtr self, IntPtr module);
        [DllImport(Lib)] public static extern IntPtr PyObject_CallObject(IntPtr function, IntPtr arguments);
        [DllImport(Lib)] public static extern IntPtr PyObject_CallOneArg(IntPtr function, IntPtr argument);
        [DllImport(Lib)] public static extern int PyCallable_Check(IntPtr value);

        // Errors
        [DllImport(Lib)] public static extern IntPtr PyErr_GetRaisedException();
        [DllImport(Lib)] public static extern void PyErr_SetRaisedException(IntPtr exception);
        [DllImport(Lib)] public static extern void PyErr_SetObject(IntPtr type, IntPtr value);
        [DllImport(Lib)] public static extern void PyErr_SetNone(IntPtr type);
        [DllImport(Lib)] public static extern void PyErr_Clear();
        [DllImport(Lib)] public static extern IntPtr PyErr_Occurred();

        // Objects
        [DllImport(Lib)] public static extern void Py_IncRef(IntPtr value);
        [DllImport(Lib)] public static extern void Py_DecRef(IntPtr value);
        [DllImport(Lib)] public static extern IntPtr Py_GetConstantBorrowed(uint id);
        [DllImport(Lib)] public static extern ulong PyType_GetFlags(IntPtr type);
        [DllImport(Lib)] public static extern int PyType_IsSubtype(IntPtr type, IntPtr parent);
        [DllImport(Lib)] public static extern IntPtr PyObject_GetAttr(IntPtr value, IntPtr name);
        [DllImport(Lib)] public static extern IntPtr PyObject_Str(IntPtr value);
        [DllImport(Lib)] public static extern IntPtr PyBool_FromLong(IntPtr value);
        [DllImport(Lib)] public static extern IntPtr PyLong_FromLongLong(long value);
        [DllImport(Lib)] public static extern IntPtr PyLong_FromUnsignedLongLong(ulong value);
        [DllImport(Lib)] public static extern long PyLong_AsLongLongAndOverflow(IntPtr value, out int overflow);
        [DllImport(Lib)] public static extern IntPtr PyFloat_FromDouble(double value);
        [DllImport(Lib)] public static extern double PyFloat_AsDouble(IntPtr value);
        [DllImport(Lib)] public static extern IntPtr PyUnicode_InternFromString(string value);
        [DllImport(Lib)] public static extern IntPtr PyUnicode_DecodeUTF16(char* text, IntPtr bytes, string errors, int* byteOrder);
        [DllImport(Lib)] public static extern byte* PyUnicode_AsUTF8AndSize(IntPtr value, out IntPtr size);
        [DllImport(Lib)] public static extern IntPtr PyTuple_New(IntPtr length);
        [DllImport(Lib)] public static extern int PyTuple_SetItem(IntPtr tuple, IntPtr index, IntPtr value); // takes the reference
        [DllImport(Lib)] public static extern IntPtr PyTuple_GetItem(IntPtr tuple, IntPtr index);
        [DllImport(Lib)] public static extern IntPtr PyTuple_Size(IntPtr tuple);
        [DllImport(Lib)] public static extern IntPtr PyList_New(IntPtr length);
        [DllImport(Lib)] public static extern int PyList_SetItem(IntPtr list, IntPtr index, IntPtr value); // takes the reference
        [DllImport(Lib)] public static extern IntPtr PySequence_Tuple(IntPtr value);
        [DllImport(Lib)] public static extern IntPtr PyDict_New();
        [DllImport(Lib)] public static extern IntPtr PyDict_Size(IntPtr dictionary);
        [DllImport(Lib)] public static extern int PyDict_SetItem(IntPtr dictionary, IntPtr key, IntPtr value);
        [DllImport(Lib)] public static extern int PyDict_SetItemString(IntPtr dictionary, string key, IntPtr value);
        [DllImport(Lib)] public static extern IntPtr PyDict_GetItemString(IntPtr dictionary, string key);
        [DllImport(Lib)] public static extern int PyDict_Next(IntPtr dictionary, ref IntPtr position, out IntPtr key, out IntPtr value);
    }
}
