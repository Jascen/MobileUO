using System;
using System.IO;
using System.Linq;
using System.Xml;

namespace MobileUO
{
    /// <summary>
    /// What of a server's folder is the player's rather than the game's, and how it is kept safe when the app first runs TazUO
    /// on a folder that the older client used. TazUO reads the older client's files where they are, and converts some of them.
    /// </summary>
    public static class PlayerData
    {
        public const string BackupFolder = "Backup from before TazUO";
        public const string OldScriptsFolder = "Old Assistant scripts";

        private const string SettingsFile = "settings.json"; // may hold the login, which stays on the device like the original
        private const string Marker = "TazUO was here.txt";

        // Beside Data these are where TazUO looks for what a player adds, all as TazUO names them
        private static readonly string[] Folders = { "Data", "LegionScripts", "iplib", "Fonts", "ExternalImages", "SoundOverrides", BackupFolder };

        /// <summary>Whether a folder of a server is the player's, so that deleting the game files must leave it.</summary>
        public static bool IsPlayers(string folderName) => Folders.Contains(folderName, StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Backs up the older client's files the first time, before TazUO sees them. If this throws, TazUO must not start.
        /// It can be interrupted anywhere: nothing but the unfinished copy is ever deleted, and the next start does it again.
        /// </summary>
        public static void Prepare(string folder)
        {
            string data = Path.Combine(folder, "Data"), marker = Path.Combine(data, Marker), backup = Path.Combine(folder, BackupFolder);

            if (!File.Exists(marker))
            {
                bool hasSettings = File.Exists(Path.Combine(folder, SettingsFile));

                // A finished backup has its final name. Without the marker the app was stopped just after it.
                if (!Directory.Exists(backup) && (Directory.Exists(data) || hasSettings))
                {
                    string unfinished = backup + " (unfinished)";

                    if (Directory.Exists(unfinished))
                        Directory.Delete(unfinished, true);

                    Directory.CreateDirectory(unfinished);

                    if (Directory.Exists(data))
                        Copy(data, Path.Combine(unfinished, "Data"), "");

                    if (hasSettings)
                        File.Copy(Path.Combine(folder, SettingsFile), Path.Combine(unfinished, SettingsFile));

                    Directory.Move(unfinished, backup);
                }

                Directory.CreateDirectory(data);
                File.WriteAllText(marker, $"TazUO first used this folder on {DateTime.Now:yyyy-MM-dd}. "
                    + $"What was here before is in the folder \"{BackupFolder}\", if there was anything.\n");
            }

            // Each time, because older profiles can also be imported later
            SaveOldScripts(data);
            KeepPaperdollPlaces(data);
        }

        private static void Copy(string from, string to, string path)
        {
            Directory.CreateDirectory(to);

            // Screenshots and pictures of the maps are never changed, and can be large
            bool pictures = path.StartsWith("/Client", StringComparison.OrdinalIgnoreCase);

            foreach (string file in Directory.GetFiles(from))
            {
                if (!pictures || !file.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                    File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
            }

            foreach (string folder in Directory.GetDirectories(from))
            {
                string name = Path.GetFileName(folder);
                Copy(folder, Path.Combine(to, name), path + "/" + name);
            }
        }

        /// <summary>
        /// MobileUO's own Assistant kept its scripts inside its profiles. TazUO can't run them, so write each to a text file where
        /// the player can read it, and where exporting the profiles takes it along.
        /// </summary>
        private static void SaveOldScripts(string data)
        {
            string profiles = Path.Combine(data, "Profiles");

            if (!Directory.Exists(profiles))
                return;

            foreach (string file in Directory.GetFiles(profiles, "*.xml"))
            {
                try
                {
                    var document = new XmlDocument();
                    document.Load(file);

                    if (document.DocumentElement?["macros"] is not { } macros)
                        continue; // such as TazUO's own macros

                    foreach (XmlElement macro in macros.ChildNodes.OfType<XmlElement>().Where(e => e.Name == "macro" && e.HasAttribute("name")))
                    {
                        string name = macro.GetAttribute("name"), target = Path.Combine(data, OldScriptsFolder, Path.GetFileNameWithoutExtension(file));
                        string script = Path.Combine(target, FileName(name) + ".txt");

                        if (File.Exists(script))
                            continue;

                        Directory.CreateDirectory(target);
                        string loop = macro.GetAttribute("loop").Equals("true", StringComparison.OrdinalIgnoreCase) ? ", repeats" : "";
                        File.WriteAllText(script + ".new", $"// {name}{loop}\n{macro.InnerText.Replace(';', '\n')}\n");
                        File.Move(script + ".new", script);
                    }
                }
                catch (Exception e) when (e is XmlException or IOException or UnauthorizedAccessException)
                {
                    // The profile itself is still there, and in the backup
                    Console.WriteLine($"Couldn't copy the old Assistant's scripts from {Path.GetFileName(file)}: {e.Message}");
                }
            }
        }

        /// <summary>
        /// Clients before TazUO kept the paperdoll's place only in the list of open windows. TazUO takes it from the profile, and
        /// always saves it there. So where it is missing, copy it over, or the paperdoll would jump to the default place.
        /// </summary>
        private static void KeepPaperdollPlaces(string data)
        {
            const string setting = "\"paperdoll_position\"";
            string profiles = Path.Combine(data, "Profiles");

            if (!Directory.Exists(profiles))
                return;

            foreach (string file in Directory.GetFiles(profiles, "profile.json", SearchOption.AllDirectories))
            {
                try
                {
                    string windows = Path.Combine(Path.GetDirectoryName(file), "gumps.xml"), profile = File.ReadAllText(file);
                    int start = profile.IndexOf('{') + 1;

                    if (start == 0 || !profile.Contains(':') || profile.Contains(setting) || !File.Exists(windows))
                        continue;

                    var document = new XmlDocument();
                    document.Load(windows);
                    XmlElement[] all = document.GetElementsByTagName("gump").OfType<XmlElement>().ToArray();
                    XmlElement[] paperdolls = all.Where(e => e.GetAttribute("type") == "9").ToArray();

                    // Those of other characters can be open too. The player's own is the one with an open backpack
                    XmlElement own = paperdolls.FirstOrDefault(p => all.Any(e => e.GetAttribute("parent") == p.GetAttribute("serial"))) ?? paperdolls.FirstOrDefault();

                    if (own == null || !int.TryParse(own.GetAttribute("x"), out int x) || !int.TryParse(own.GetAttribute("y"), out int y))
                        continue;

                    File.WriteAllText(file + ".new", profile.Insert(start, $"\n  {setting}: {{ \"X\": {x}, \"Y\": {y} }},"));
                    File.Replace(file + ".new", file, null);
                }
                catch (Exception e) when (e is XmlException or IOException or UnauthorizedAccessException)
                {
                    // Only the paperdoll's place is lost
                    Console.WriteLine($"Couldn't keep the paperdoll's place: {e.Message}");
                }
            }
        }

        private static string FileName(string name)
        {
            string safe = string.Concat(name.Select(c => char.IsControl(c) || "/\\:*?\"<>|%".IndexOf(c) >= 0 ? $"%{(int)c:X2}" : c.ToString()));
            return safe.StartsWith(".") ? "_" + safe : safe;
        }
    }
}
