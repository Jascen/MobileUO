# Why IronPython doesn't seem to be a good fit

TazUO runs its Python scripts with IronPython 3.4.2. This is what was found when trying to use it in MobileUO, on 2026-12-30. The decision is number 68 in [DECISIONS.md](DECISIONS.md).

## In short

IronPython is made for a runtime that can create code while it runs. IL2CPP can't: everything is compiled before the app ships. IronPython has an interpreter that avoids most of this, but not all, and what is left has to be worked around from outside.

- **It never ran on IL2CPP.** Each fix led to another failure, in a different tool.
- **The fixes are fragile.** They use IronPython's private members, a generated DLL and changed copies of its own DLLs. An IronPython or Unity update could break any of them.
- **Gaps would remain,** and players would only find them when a script reached one.

This isn't proof that it can't be done. The last failure might be fixable. The work was stopped because the cost kept growing with nothing yet running on a phone.

## What was tested

Only on a Mac, with .NET 10 set to forbid run-time code (`IsDynamicCodeSupported=false`). That is close to IL2CPP, but not the same. IronPython never ran in the iOS Simulator, on an iPad or on Android. TazUO's real script API wasn't used either, only a small stand-in for it.

| | Normal | Run-time code forbidden | Forbidden, with fixes 1 and 2 |
|---|---|---|---|
| Test scripts that pass, of 51 | 51 | 0 | 48 |
| Standard library modules that import | 167 | not tried | 167 |
| Starting the engine | about 0.2 s | - | about 0.2 s |
| 300,000 passes of a loop | 0.07 s | - | 0.23 s |
| 50,000 calls to a Python method | 0.01 s | - | 0.17 s |
| 50,000 reads from a C# object | 0.02 s | - | 0.04 s |

App size, memory and speed on a phone are unknown.

## What went wrong, in order

### 1. Every script failed, even `print(1+1)`

    PlatformNotSupportedException: Dynamic code generation is not supported on this platform.
       at System.Reflection.Emit.DynamicMethod..ctor(...)
       at Microsoft.Scripting.Interpreter.LightLambda.MakeRunDelegateCtor(Type delegateType)

- **Cause:** the interpreter itself uses a `DynamicMethod` to make some of its delegates.
- **Fix:** put ready-made entries for four delegate types in its private cache, `LightLambda._runCache`. Also set `CompilationThreshold` to the highest number and `LightweightScopes` to true, so that it never compiles.

### 2. Every Python class failed

- **Cause:** IronPython creates a .NET type for each kind of base class (`NewTypeMaker`).
- **Fix:** generate 88 of those types ahead of time into a DLL of about 200 KB, and register them through private members. Importing the standard library needs 25 of them; built-in exceptions need none.

### 3. Unity's stripper couldn't write the generated types

- **Cause:** two methods had a branch pointing past their end, which IronPython's generator leaves behind.
- **Fix:** repair them after generating.

### 4. IL2CPP rejected IronPython's own DLLs

    InvalidOperationException: Default value for length must be null.

- **Cause:** IL2CPP doesn't accept a parameter of type `object` whose default is a number. It appears once the DLLs are kept whole, which scripts need because members are found by name. There are five:
  - `_TextIOBase.read` (`length`), in `IronPython.dll`
  - `itertools.count` (`start` and `step`) and `faulthandler`'s `dump_traceback` and `enable` (`file`), in `IronPython.Modules.dll`
- **Fix:** remove those defaults from copies of the DLLs. This is the first fix that changes IronPython itself.

### 5. IL2CPP rejected a generated type

    IL2CPP error for method '...Py_PythonDateTime_date::replace(...)'
    InvalidOperationException: Stack empty.

- **Not fixed.** Leaving `datetime.date` out might get past it, but scripts couldn't make a class based on it. Work stopped here.

## What would still be missing

With fixes 1 and 2, on the Mac:

- **More than about 15 arguments in one call,** such as a long `print`, fails.
- **Passing a Python function where .NET wants a delegate** fails. In TazUO's API that affects one method, `ScheduleTimedCallback`. The others take callbacks as plain objects, and a stand-in for that worked.
- **A class based on any .NET type that wasn't generated ahead of time** would fail.

Not caused by IL2CPP, and the same on a desktop:

- `async` isn't supported.
- 12 of the standard library modules tried don't import, among them `lzma`, `cProfile` and `doctest`.

## Useful for whatever comes next

- **Size of the script API:** `LegionAPI.cs` has 5,514 lines and about 230 public members. With the 51 files in `ApiClasses`, there are about 331 public methods. These are rough counts by text search. A bridge from another Python would have to cover this.
- **Stopping an endless loop:** TazUO uses `Thread.Interrupt`, which can't stop a loop that never waits. Two other ways stopped one within 2 ms on the Mac:
  - a trace function, called for each line
  - a check added to each `while`: `while X:` becomes `while check() or X:`, where `check` returns false, or throws when the script must stop. Line numbers stay the same. It doesn't cover an endless `for` loop.
- **A correction:** the known issues in `DECISIONS.md` say `libMono.Unix.dylib` is Intel only. The package also has an Apple silicon one, which worked in these tests outside Unity. Its import settings leave it off for the Unity editor.
