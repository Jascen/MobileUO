# MobileUO: the Python half of the bridge to TazUO's script API. Runs once in each script's own interpreter.
# The functions that start with "_net_" are C#, see PythonSession.cs.
import builtins, enum, sys, time, types


class ScriptStopped(BaseException):
    """The player stopped the script. Not an Exception, so "except Exception" lets it through."""


class NetObject:
    """An object that lives in C#. Its members are looked up once for each C# type."""
    __slots__ = ("_h", "__weakref__")

    def __init__(self, handle):
        self._h = handle

    def __del__(self, _release=_net_release):
        if hasattr(self, "_h"):  # it hasn't if the script was stopped while this was being made
            _release(self._h)

    def __eq__(self, other):
        return _net_equals(self._h, other) if isinstance(other, NetObject) else NotImplemented

    def __hash__(self):
        return _net_hash(self._h)

    def __str__(self):
        return _net_text(self._h, 0)

    def __repr__(self):
        return _net_text(self._h, 1)


class NetList(list):
    """A copy of a C# list or array, which some scripts ask for its Count or Length."""
    __slots__ = ()
    Count = Length = property(len)

    def Contains(self, value):
        return value in self


_types = {}


def _type(id):
    if (found := _types.get(id)) is not None:
        return found

    name, base, flags, members = _net_describe(id)

    if flags is not None:  # an enum: its members are names and numbers
        found = (enum.IntFlag if flags else enum.IntEnum)(name, members, module="API")
    else:
        body = {"__slots__": (), "__module__": "API"}

        for member, kind, number, writable in members:
            if kind == 0:
                body[member] = _property(number, writable)
            elif kind == 1:
                body[member] = _method(member, number)
            elif kind == 2:
                body[member] = _type(number)
            elif kind == 4:
                body[member] = _net_static(number)
            else:  # it can stand in for its serial
                body["__int__"] = body["__index__"] = lambda self: _net_number(self._h)

        found = type(name, (NetObject if base is None else _type(base),), body)

    _types[id] = found
    return found


def _property(number, writable):
    def get(self):
        return _net_get(self._h, number)

    def set(self, value):
        _net_set(self._h, number, value)

    return property(get, set if writable else None)


def _method(name, number):
    def call(self, *args, **named):
        return _net_call(self._h, number, args, named)

    call.__name__ = call.__qualname__ = name
    return call


def _enum(id, value):
    try:
        return _type(id)(value)
    except ValueError:
        return value


class _Output:
    encoding, errors, closed = "utf-8", "replace", False

    def __init__(self):
        self._line = ""

    def write(self, text):
        *lines, self._line = (self._line + text).split("\n")
        for line in lines:
            _net_print(line)
        return len(text)

    def flush(self):
        if self._line:
            _net_print(self._line)
            self._line = ""

    def isatty(self):
        return False


class _NoDotNet:
    """Says why a script made for IronPython can't have .NET, instead of only that a module is missing."""

    @staticmethod
    def find_spec(name, path=None, target=None):
        if name.partition(".")[0] in ("clr", "System", "Microsoft", "ClassicUO", "IronPython"):
            raise ImportError(f"'{name}' is part of .NET, which scripts can't use on this device", name=name)


sys.stdout = sys.stderr = _Output()
sys.meta_path.insert(0, _NoDotNet)
time.sleep = _net_sleep  # Python's own can't be woken when the player stops the script


def _run(source, file, folders, api):
    sys.path += folders
    sys.argv = [file]
    builtins.API = sys.modules["API"] = api
    main = sys.modules["__main__"] = types.ModuleType("__main__")
    main.__file__ = file

    try:
        exec(compile(source, file, "exec", dont_inherit=True), main.__dict__)
    except SystemExit:
        pass
    finally:
        sys.stdout.flush()


def _join(everything):
    """Waits a moment for threads the script started. Returns how many are left."""
    if (threading := sys.modules.get("threading")) is None:
        return 0

    # A thread that was stopped firmly may still be on the list
    left = [t for t in threading.enumerate() if t is not threading.current_thread() and t.is_alive() and (everything or not t.daemon)]
    left = [t for t in left if not isinstance(t, (threading._MainThread, threading._DummyThread))]

    if left:
        left[0].join(0.05)

    return len(left)


def _describe_error(error):
    import traceback
    return "".join(traceback.format_exception_only(error)).strip(), "".join(traceback.format_exception(error))
