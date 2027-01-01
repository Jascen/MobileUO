// MobileUO: the parts of CPython's C API the scripts need. See DECISIONS.md, 69.
// TazUO.dll is the same for iOS and Android, but the library's name isn't. PlatformImportGenerator writes an import for each
// of them, and the method here picks one.

using System;
using System.Runtime.InteropServices;

namespace ClassicUO.LegionScripting.CPython
{
    /// <summary>Gives every partial method of a class a library call for iOS and one for Android.</summary>
    [AttributeUsage(AttributeTargets.Class)]
    internal sealed class PlatformImportAttribute : Attribute
    {
        public PlatformImportAttribute(string ios, string android) { }
    }

    [PlatformImport("@rpath/Python.framework/Python", "libpython3.15.so")]
    internal static unsafe partial class PythonLibrary
    {
        /// <summary>Which of the two libraries to call. Set by Unity at startup, before anything here is used.</summary>
        internal static bool OnAndroid;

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
        public static partial IntPtr PyInitConfig_Create();
        public static partial void PyInitConfig_Free(IntPtr config);
        public static partial int PyInitConfig_SetInt(IntPtr config, string name, long value);
        public static partial int PyInitConfig_SetStr(IntPtr config, string name, string value);
        public static partial int PyInitConfig_GetError(IntPtr config, out IntPtr message);
        public static partial int Py_InitializeFromInitConfig(IntPtr config);

        // Threads and interpreters
        public static partial int PyGILState_Ensure();
        public static partial void PyGILState_Release(int state);
        public static partial IntPtr PyEval_SaveThread();
        public static partial void PyEval_RestoreThread(IntPtr thread);
        public static partial IntPtr PyThreadState_GetUnchecked();
        public static partial IntPtr PyThreadState_Swap(IntPtr thread);
        public static partial IntPtr PyThreadState_New(IntPtr interpreter);
        public static partial void PyThreadState_Clear(IntPtr thread);
        public static partial void PyThreadState_DeleteCurrent();
        public static partial int PyThreadState_SetAsyncExc(UIntPtr threadId, IntPtr exception);
        public static partial UIntPtr PyThread_get_thread_ident();
        public static partial IntPtr PyInterpreterState_Get();
        public static partial Status Py_NewInterpreterFromConfig(out IntPtr thread, ref InterpreterConfig config);
        public static partial void Py_EndInterpreter(IntPtr thread);
        public static partial void PyEval_SetTrace(IntPtr function, IntPtr argument);
        public static partial void PyEval_SetTraceAllThreads(IntPtr function, IntPtr argument);

        // Running
        public static partial IntPtr Py_CompileString(byte[] source, string file, int start);
        public static partial IntPtr PyEval_EvalCode(IntPtr code, IntPtr globals, IntPtr locals);
        public static partial IntPtr PyImport_AddModuleRef(string name);
        public static partial IntPtr PyModule_GetDict(IntPtr module);
        public static partial IntPtr PyCFunction_NewEx(IntPtr definition, IntPtr self, IntPtr module);
        public static partial IntPtr PyObject_CallObject(IntPtr function, IntPtr arguments);
        public static partial IntPtr PyObject_CallOneArg(IntPtr function, IntPtr argument);
        public static partial int PyCallable_Check(IntPtr value);

        // Errors
        public static partial IntPtr PyErr_GetRaisedException();
        public static partial void PyErr_SetRaisedException(IntPtr exception);
        public static partial void PyErr_SetObject(IntPtr type, IntPtr value);
        public static partial void PyErr_SetNone(IntPtr type);
        public static partial void PyErr_Clear();
        public static partial IntPtr PyErr_Occurred();

        // Objects
        public static partial void Py_IncRef(IntPtr value);
        public static partial void Py_DecRef(IntPtr value);
        public static partial IntPtr Py_GetConstantBorrowed(uint id);
        public static partial ulong PyType_GetFlags(IntPtr type);
        public static partial int PyType_IsSubtype(IntPtr type, IntPtr parent);
        public static partial IntPtr PyObject_GetAttr(IntPtr value, IntPtr name);
        public static partial IntPtr PyObject_Str(IntPtr value);
        public static partial IntPtr PyBool_FromLong(IntPtr value);
        public static partial IntPtr PyLong_FromLongLong(long value);
        public static partial IntPtr PyLong_FromUnsignedLongLong(ulong value);
        public static partial long PyLong_AsLongLongAndOverflow(IntPtr value, out int overflow);
        public static partial IntPtr PyFloat_FromDouble(double value);
        public static partial double PyFloat_AsDouble(IntPtr value);
        public static partial IntPtr PyUnicode_InternFromString(string value);
        public static partial IntPtr PyUnicode_DecodeUTF16(char* text, IntPtr bytes, string errors, int* byteOrder);
        public static partial byte* PyUnicode_AsUTF8AndSize(IntPtr value, out IntPtr size);
        public static partial IntPtr PyTuple_New(IntPtr length);
        public static partial int PyTuple_SetItem(IntPtr tuple, IntPtr index, IntPtr value); // takes the reference
        public static partial IntPtr PyTuple_GetItem(IntPtr tuple, IntPtr index);
        public static partial IntPtr PyTuple_Size(IntPtr tuple);
        public static partial IntPtr PyList_New(IntPtr length);
        public static partial int PyList_SetItem(IntPtr list, IntPtr index, IntPtr value); // takes the reference
        public static partial IntPtr PySequence_Tuple(IntPtr value);
        public static partial IntPtr PyDict_New();
        public static partial IntPtr PyDict_Size(IntPtr dictionary);
        public static partial int PyDict_SetItem(IntPtr dictionary, IntPtr key, IntPtr value);
        public static partial int PyDict_SetItemString(IntPtr dictionary, string key, IntPtr value);
        public static partial IntPtr PyDict_GetItemString(IntPtr dictionary, string key);
        public static partial int PyDict_Next(IntPtr dictionary, ref IntPtr position, out IntPtr key, out IntPtr value);
    }
}
