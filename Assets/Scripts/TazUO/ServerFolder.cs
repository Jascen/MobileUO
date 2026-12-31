using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

namespace MobileUO
{
    /// <summary>
    /// TazUO remembers its folder for as long as the app runs, and MobileUO has a folder for each server. So TazUO is always given
    /// the same path: a link, which is pointed at the chosen server's folder before each start.
    /// </summary>
    internal static class ServerFolder
    {
        private static string _givenBefore; // what TazUO remembers

        /// <summary>Returns the path to give to TazUO for a server's folder.</summary>
        public static string Use(string folder)
        {
            string path = TryLink(folder) ?? folder;

            if (_givenBefore != null && _givenBefore != path)
                throw new InvalidOperationException("Close the app completely and open it again to play on another server.");

            _givenBefore = path;
            return path;
        }

        private static string TryLink(string folder)
        {
            try
            {
                string link = Path.Combine(LinksFolder(), "TazUO-server");
                unlink(link); // the link itself, never what it points to; does nothing to a real folder

                if (symlink(folder, link) == 0)
                    return link;

                Debug.LogWarning($"Couldn't make a link to the server's folder: error {Marshal.GetLastWin32Error()}");
            }
            catch (Exception e)
            {
                Debug.LogWarning("Couldn't make a link to the server's folder: " + e.Message);
            }

            return null;
        }

        private static string LinksFolder()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            // Unity's own is on the shared storage, where Android allows no links
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            using var cache = activity.Call<AndroidJavaObject>("getCacheDir");
            return cache.Call<string>("getAbsolutePath");
#else
            Directory.CreateDirectory(Application.temporaryCachePath);
            return Application.temporaryCachePath;
#endif
        }

#if UNITY_IOS && !UNITY_EDITOR
        private const string C = "__Internal";
#else
        private const string C = "libc";
#endif

        [DllImport(C, SetLastError = true)] private static extern int symlink(string target, string link);
        [DllImport(C, SetLastError = true)] private static extern int unlink(string path);
    }
}
