using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClassicUO.Utility;
using UnityEngine;

namespace MobileUO.TazUOTests
{
    /// <summary>
    /// Press Play in GameFileTest.unity to read a UO folder. The report and summary go to the app's data folder.
    /// Command line: -uoPath, -uoVersion and -uoReport override the fields; -uoReport also quits when done.
    /// </summary>
    public class GameFileTest : MonoBehaviour
    {
        [Tooltip("Folder holding tiledata.mul. Empty: first matching folder in the app's data folder.")]
        public string uoPath;
        public string clientVersion = "7.0.9.0";

        private readonly List<string> _lines = new List<string>();

        private IEnumerator Start()
        {
            // The loaders create textures through this; it must exist before they run.
            if (!UnityMainThreadDispatcher.Exists())
                new GameObject("Main thread dispatcher").AddComponent<UnityMainThreadDispatcher>();

            _lines.Add("Reading game files...");
            yield return null;
            yield return null;

            string report = Argument("-uoReport");
            int exitCode = 0;

            try
            {
                _lines.Add(SqliteCheck.Run(Application.temporaryCachePath));
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                _lines.Add("SQLITE FAILED: " + e.Message);
                exitCode = 1;
            }

            try
            {
                Run(report ?? Path.Combine(Application.persistentDataPath, "tazuo-game-files.txt"));
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                _lines.Add("FAILED: " + e.Message);
                exitCode = 1;
            }

            foreach (string line in _lines)
                Debug.Log("[TazUO test] " + line);

            // A file is easier to collect from a phone than its log.
            File.WriteAllLines(Path.Combine(Application.persistentDataPath, "tazuo-test-summary.txt"), _lines);

#if UNITY_EDITOR
            if (report != null)
                UnityEditor.EditorApplication.Exit(exitCode);
#endif
        }

        private void Run(string reportPath)
        {
#if !DEV_REFERENCE
            // Kept apart from the real app data so a test never touches the player's files.
            string root = Path.Combine(Application.temporaryCachePath, "TazUOTest");
            Directory.CreateDirectory(root);
            ClassicUO.AppPaths.WritableRoot = root;
#endif
            string folder = Argument("-uoPath") ?? (string.IsNullOrWhiteSpace(uoPath) ? FindUoFolder() : uoPath);
            string versionText = Argument("-uoVersion") ?? clientVersion;

            if (!ClientVersionHelper.IsClientVersionValid(versionText, out ClientVersion version))
                throw new ArgumentException("Not a client version: " + versionText);

            using (var output = new StreamWriter(reportPath))
                _lines.AddRange(GameFileReport.Create(folder, version, output));

            _lines[0] = $"{Path.GetFileName(folder)} as client {versionText}";
            _lines.Add($"{Application.platform}, Unity {Application.unityVersion}, {SystemInfo.deviceModel}, {SystemInfo.operatingSystem}");
            _lines.Add("Report: " + reportPath);
        }

        private static string FindUoFolder() =>
            Directory.GetDirectories(Application.persistentDataPath).FirstOrDefault(d =>
                Directory.GetFiles(d).Any(f => string.Equals(Path.GetFileName(f), "tiledata.mul", StringComparison.OrdinalIgnoreCase)))
            ?? throw new DirectoryNotFoundException("No folder with tiledata.mul in " + Application.persistentDataPath);

        private static string Argument(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        private void OnGUI()
        {
            GUI.matrix = Matrix4x4.Scale(Vector3.one * Mathf.Max(1f, Screen.height / 600f));
            GUILayout.Label(string.Join("\n", _lines));
        }
    }
}
