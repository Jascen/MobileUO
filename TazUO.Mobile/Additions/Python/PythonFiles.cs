// MobileUO: gets Python's standard library out of the Android app. See DECISIONS.md, 108.

using System;
using System.IO;
using System.IO.Compression;

namespace ClassicUO.LegionScripting.CPython
{
    internal static class PythonFiles
    {
        private const string Prefix = "python-";

        /// <summary>
        /// Unpacks assets/python.zip, unless an earlier start did. Returns Python's home folder, or null if the app has no Python.
        /// </summary>
        public static string Unpack(string apk, string storage)
        {
            using ZipArchive app = ZipFile.OpenRead(apk);
            ZipArchiveEntry id = app.GetEntry("assets/python.txt"), files = app.GetEntry("assets/python.zip");

            if (id == null || files == null)
                return null;

            using var reader = new StreamReader(id.Open());
            string home = Path.Combine(storage, Prefix + reader.ReadToEnd().Trim());

            if (Directory.Exists(home))
                return home;

            // What an older app or an interrupted start left
            if (Directory.Exists(storage))
                foreach (string old in Directory.GetDirectories(storage, Prefix + "*"))
                    Directory.Delete(old, true);

            // Renamed once complete, so that a half unpacked one is never used
            string unfinished = home + ".unfinished", zip = home + ".zip";
            Directory.CreateDirectory(storage);

            try
            {
                using (Stream from = files.Open())
                using (FileStream to = File.Create(zip))
                    from.CopyTo(to);

                ZipFile.ExtractToDirectory(zip, unfinished);
                Directory.Move(unfinished, home);
            }
            finally
            {
                File.Delete(zip);
            }

            return home;
        }
    }
}
