// MobileUO: what the script editor's API panel lists: everything a script can write straight after "API.". The names come from
// TazUO's own class, so a new member appears by itself, and the descriptions from the reference TazUO generates from it.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ClassicUO.LegionScripting;
using ClassicUO.LegionScripting.CPython;

namespace ClassicUO
{
    internal static class ScriptApiList
    {
        public sealed class Entry
        {
            /// <summary>What is inserted, such as "API.FindType(graphic)". Only has the parameters that are needed.</summary>
            public string Code;

            public string Name, Description;

            /// <summary>The first parameter to fill in, as a place in <see cref="Code"/>. Without one the length is 0.</summary>
            public int PlaceholderStart, PlaceholderLength;
        }

        public const string Prefix = "API.";

        // Public for TazUO itself, and no use to a script
        private static readonly HashSet<string> Hidden = new HashSet<string> { nameof(LegionAPI.Dispose), nameof(LegionAPI.CancellationToken) };

        private static List<Entry> _all;

        /// <summary>Properties first, then methods, each by name.</summary>
        public static IReadOnlyList<Entry> All => _all ??= Read();

        private static List<Entry> Read()
        {
            List<PythonMembers.Entry> members = PythonMembers.Of(typeof(LegionAPI)).Members
                .Where(m => m.Kind is PythonMembers.Property or PythonMembers.Method && !Hidden.Contains(m.Name))
                .OrderBy(m => m.Kind).ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToList();
            Dictionary<string, Queue<string>> descriptions = ReadDescriptions(new HashSet<string>(members.Select(m => m.Name)));
            var entries = new List<Entry>();

            foreach (PythonMembers.Entry member in members)
            {
                descriptions.TryGetValue(member.Name, out Queue<string> texts);

                if (member.Kind == PythonMembers.Property)
                {
                    entries.Add(new Entry { Name = member.Name, Code = Prefix + member.Name, Description = Next(texts) });
                    continue;
                }

                // Both are in the order of TazUO's source
                foreach (PythonMembers.Overload overload in member.Overloads)
                {
                    string[] needed = overload.Parameters.Where(p => !p.HasDefaultValue).Select(p => p.Name).ToArray();
                    string start = $"{Prefix}{member.Name}(";

                    entries.Add(new Entry
                    {
                        Name = member.Name, Code = start + string.Join(", ", needed) + ")", Description = Next(texts),
                        PlaceholderStart = start.Length, PlaceholderLength = needed.Length > 0 ? needed[0].Length : 0
                    });
                }
            }

            return entries;
        }

        private static string Next(Queue<string> texts) => texts is { Count: > 0 } ? texts.Dequeue() : string.Empty;

        // A heading for each member, then its type or parameters, and then what it does. An overload has a heading of its own.
        private static Dictionary<string, Queue<string>> ReadDescriptions(HashSet<string> names)
        {
            var found = new Dictionary<string, Queue<string>>();
            using Stream stream = typeof(ScriptApiList).Assembly.GetManifestResourceStream("TazUO.Python.LegionAPI.md");

            if (stream == null)
                return found;

            using var reader = new StreamReader(stream);
            string name = null;
            var text = new StringBuilder();

            void Finish()
            {
                if (name == null)
                    return;

                if (!found.TryGetValue(name, out Queue<string> texts))
                    found[name] = texts = new Queue<string>();

                texts.Enqueue(FirstSentence(text.ToString()));
                name = null;
            }

            while (reader.ReadLine() is { } line)
            {
                line = line.Trim();

                if (line.StartsWith("#"))
                {
                    Finish();
                    text.Clear();
                    string heading = line.TrimStart('#').Trim(' ', '`');
                    name = names.Contains(heading) ? heading : null;
                }
                else if (name == null || text.Length == 0 && (line.Length == 0 || line.StartsWith("**Type:**") || line.StartsWith("`(")))
                {
                    // Nothing of the description yet
                }
                else if (line.Length == 0 || StartsSentence(text, line) || line.StartsWith("**") || line.StartsWith("```") || line.StartsWith("---") || line.StartsWith(":::"))
                {
                    Finish();
                }
                else
                {
                    text.Append(text.Length > 0 ? " " : "").Append(line);
                }
            }

            Finish();
            return found;
        }

        // Some lines end without a full stop
        private static bool StartsSentence(StringBuilder text, string line) => text.Length > 0 && char.IsUpper(line[0]) && char.IsLetterOrDigit(text[text.Length - 1]);

        private static string FirstSentence(string text)
        {
            text = text.Replace("`", "");

            // Not at "e.g. " or the like: a sentence goes on with a capital
            for (int i = text.IndexOf(". ", StringComparison.Ordinal); i >= 0; i = text.IndexOf(". ", i + 1, StringComparison.Ordinal))
            {
                if (i + 2 < text.Length && char.IsUpper(text[i + 2]))
                    return text.Substring(0, i + 1);
            }

            return text;
        }
    }
}
