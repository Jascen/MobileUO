// MobileUO: what a script can see of a C# type. Looked up once by reflection, which IL2CPP allows, so nothing has to be
// generated and a new member in TazUO's script API needs no work here.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace ClassicUO.LegionScripting.CPython
{
    internal sealed class PythonMembers
    {
        public const int Property = 0, Method = 1, Enum = 2, Number = 3, Static = 4;

        public sealed class Entry
        {
            public string Name;
            public int Kind;
            public int Id;
            public bool Writable;
            public FieldInfo Field;
            public MethodInfo Getter, Setter;
            public Type ValueType;
            public Overload[] Overloads;
        }

        public sealed class Overload
        {
            public MethodInfo Method;
            public ParameterInfo[] Parameters;
            public object[] Defaults;
        }

        private static readonly Dictionary<Type, PythonMembers> ByType = new Dictionary<Type, PythonMembers>();
        private static readonly List<PythonMembers> ById = new List<PythonMembers>();
        private static readonly List<Entry> Entries = new List<Entry>();

        public int Id;
        public Type Type;
        public PythonMembers Base;
        public List<Entry> Members = new List<Entry>();

        /// <summary>The implicit conversion to a number that TazUO's entities have, so they can be passed as a serial.</summary>
        public MethodInfo ToNumber;

        public static PythonMembers Of(Type type)
        {
            lock (ByType)
            {
                if (ByType.TryGetValue(type, out PythonMembers found))
                    return found;

                found = new PythonMembers { Type = type, Id = ById.Count };
                ById.Add(found);
                ByType[type] = found;
                found.Fill();
                return found;
            }
        }

        public static PythonMembers Get(int id)
        {
            lock (ByType)
                return ById[id];
        }

        public static Entry GetEntry(int id)
        {
            lock (ByType)
                return Entries[id];
        }

        private void Fill()
        {
            if (Type.IsEnum)
                return;

            if (Type.BaseType != null && Type.BaseType != typeof(object) && Type.BaseType != typeof(ValueType))
            {
                Base = Of(Type.BaseType);
                ToNumber = Base.ToNumber;
            }

            const BindingFlags Own = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

            foreach (PropertyInfo property in Type.GetProperties(Own))
                if (property.GetIndexParameters().Length == 0 && property.GetGetMethod() is { } getter)
                    Add(new Entry { Name = property.Name, Kind = Property, Getter = getter, Setter = property.GetSetMethod(), Writable = property.GetSetMethod() != null, ValueType = property.PropertyType });

            foreach (FieldInfo field in Type.GetFields(Own))
                Add(new Entry { Name = field.Name, Kind = Property, Field = field, Writable = !field.IsInitOnly && !field.IsLiteral, ValueType = field.FieldType });

            foreach (IGrouping<string, MethodInfo> group in Type.GetMethods(Own).Where(m => !m.IsSpecialName && !m.IsGenericMethod).GroupBy(m => m.Name))
                if (!group.Key.StartsWith("__") && group.Key != nameof(GetHashCode))
                    Add(new Entry { Name = group.Key, Kind = Method, Overloads = group.Select(Prepare).ToArray() });

            foreach (Type nested in Type.GetNestedTypes(BindingFlags.Public))
                if (nested.IsEnum || nested.IsAbstract && nested.IsSealed)
                    Members.Add(new Entry { Name = nested.Name, Kind = nested.IsEnum ? Enum : Static, Id = Of(nested).Id });

            if (Type.GetMethods(Own).FirstOrDefault(m => m.Name == "op_Implicit" && m.ReturnType == typeof(uint)) is { } convert)
            {
                ToNumber = convert;
                Members.Add(new Entry { Name = "", Kind = Number });
            }
        }

        private void Add(Entry entry)
        {
            entry.Id = Entries.Count;
            Entries.Add(entry);
            Members.Add(entry);
        }

        private static Overload Prepare(MethodInfo method)
        {
            ParameterInfo[] parameters = method.GetParameters();
            var defaults = new object[parameters.Length];

            for (int i = 0; i < parameters.Length; i++)
            {
                if (!parameters[i].HasDefaultValue)
                    continue;

                Type type = parameters[i].ParameterType;
                object value = parameters[i].DefaultValue;
                type = Nullable.GetUnderlyingType(type) ?? type;

                if (value != null && type.IsEnum)
                    value = System.Enum.ToObject(type, value);
                else if (value == null && type.IsValueType && type == parameters[i].ParameterType)
                    value = Activator.CreateInstance(type);

                defaults[i] = value;
            }

            return new Overload { Method = method, Parameters = parameters, Defaults = defaults };
        }
    }
}
