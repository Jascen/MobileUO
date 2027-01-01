// MobileUO: TazUO shows a crash report as a page in the browser, which a phone can't open. This keeps the reports as text in the
// app's own folder, where the app's menu can copy or save them, and writes them to MobileUO's console.

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using ClassicUO.Configuration;
using UnityEngine;

namespace ClassicUO
{
    public static class CrashReports
    {
        private const int Longest = 100_000; // characters in the file. The same error can come back many times

        private static readonly object Lock = new object();
        private static string _header, _last;
        private static bool _startedFile;

        // TazUO says to send the report, but not where it is
        private static readonly Dictionary<string, string> Texts = new Dictionary<string, string>
        {
            ["crash_restart_recovered"] =
                "TazUO crashed and was restarted, so you are back at the login screen.\n\nIf this keeps happening, please send us the crash report. The menu at the top right can copy or save it.",
            ["crash_restart_limit_reached"] =
                "TazUO crashed repeatedly in a short time and has to close.\n\nPlease send us the crash report. The menu at the top right can copy or save it."
        };

        /// <summary>
        /// Where the reports of the last run that had any are. Not in a server's folder, because the menu must find it before a server
        /// is chosen. Null until <see cref="Prepare"/>.
        /// </summary>
        public static string FilePath { get; private set; }

        /// <summary>Whether there is a report to copy or save.</summary>
        public static bool Any { get; private set; }

        /// <summary>Call this on Unity's main thread before the rest. A crash can be on another one, where Unity doesn't answer.</summary>
        public static void Prepare()
        {
            if (FilePath != null)
                return;

            _header = $"MobileUO {Application.version}, {Application.platform}, {SystemInfo.deviceModel}, {SystemInfo.operatingSystem}";
            FilePath = Path.Combine(Application.persistentDataPath, "MobileUO-crash-report.txt");
            Any = File.Exists(FilePath);
        }

        /// <summary>The text of the reports, or null if it can't be read.</summary>
        public static string Read()
        {
            lock (Lock)
            {
                try
                {
                    return File.ReadAllText(FilePath);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("Couldn't read the crash report: " + e.Message);
                    return null;
                }
            }
        }

        /// <summary>Keeps a report. Never throws, because TazUO may be in the middle of a crash.</summary>
        internal static void Add(string report)
        {
            try
            {
                // An error, because the console leaves out lesser messages until the player asks for them
                Debug.LogError(report);
                Reword();
                Write(report);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Couldn't keep the crash report: " + e.Message);
            }
        }

        private static void Write(string report)
        {
            lock (Lock)
            {
                if (FilePath == null || report == _last)
                    return;

                string text = $"{_header}\n{DateTime.Now:yyyy-MM-dd HH:mm:ss}\n\n{report}\n";

                // One crash can lead to the next, so those of one run stay together
                if (_startedFile && new FileInfo(FilePath) is { Exists: true } file && file.Length + text.Length <= Longest)
                    File.AppendAllText(FilePath, "\n----------------------------------------\n\n" + text);
                else
                    File.WriteAllText(FilePath, text);

                _last = report;
                _startedFile = true;
                Any = true;
            }
        }

        /// <summary>
        /// TazUO asks for these texts right after the report. Done each time, because choosing a language loads them again. Only on
        /// the game's thread, which is the one that reads them.
        /// </summary>
        private static void Reword()
        {
            if (Thread.CurrentThread != CUOEnviroment.GameThread)
                return;

            FieldInfo field = typeof(TazLang).GetField("_strings", BindingFlags.Static | BindingFlags.NonPublic)
                ?? throw new MissingFieldException(nameof(TazLang), "_strings");
            var strings = (Dictionary<string, string>)field.GetValue(null);

            foreach (KeyValuePair<string, string> text in Texts)
                strings[text.Key] = text.Value;
        }
    }
}
