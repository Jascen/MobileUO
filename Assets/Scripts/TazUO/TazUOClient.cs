using System;
using ClassicUO;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace MobileUO
{
    /// <summary>
    /// What the app's own scripts use of TazUO. They are compiled together with the older client, which has types of the same
    /// names as TazUO.dll, so they can't use the DLL themselves. Nothing public here may show a type of the DLL.
    /// </summary>
    public static class TazUOClient
    {
        private static readonly List<RaycastResult> Hits = new List<RaycastResult>();
        private static bool _connected;

        public static bool IsRunning => TazUOHost.IsRunning;
        public static bool IsInGame => TazUOHost.IsInGame;
        public static bool HasRoomAroundGame => TazUOHost.HasRoomAroundGame;

        /// <summary>The FPS Cap in TazUO's options.</summary>
        public static int FrameRate => TazUOHost.FrameRate;

        /// <summary>Whether the joystick has its place on the screen now. TazUO's larger windows may cover it.</summary>
        public static bool ShowsJoystick => TazUOHost.ShowsJoystick;

        /// <summary>Starts TazUO and returns once its login screen has loaded.</summary>
        /// <param name="folder">Where the player's files for this server are.</param>
        /// <param name="uoFolder">Where the game files are, if not in the same folder.</param>
        public static void Start(string folder, string uoFolder, string clientVersion, string address, ushort port, bool useEncryption, bool touch)
        {
            // TazUO creates textures through this. The one in the scene belongs to the older client.
            if (!UnityMainThreadDispatcher.Exists())
                new GameObject("TazUO main thread dispatcher").AddComponent<UnityMainThreadDispatcher>();

            Connect();
            PlayerData.Prepare(folder);

            string path = ServerFolder.Use(folder);
            AppPaths.WritableRoot = path;

            TazUOHost.Start(new TazUOOptions
            {
                // By its own path: TazUO warns at each login if they are inside its folder, but here they always are
                UoFolder = string.IsNullOrEmpty(uoFolder) ? folder : uoFolder,
                ClientVersion = clientVersion,
                ServerAddress = address,
                ServerPort = port,
                UseEncryption = useEncryption,
                TouchControls = touch
            });
        }

        /// <summary>Runs one frame. Returns false once TazUO has closed.</summary>
        public static bool Tick(float seconds) => TazUOHost.Tick(seconds);

        /// <summary>Copies the last frame to the screen.</summary>
        public static void Present() => TazUOHost.Present();

        public static void FocusChanged(bool focused) => TazUOHost.FocusChanged(focused);
        public static void Stop() => TazUOHost.Stop();
        public static void LogIn() => TazUOHost.LogIn();
        public static void Quit() => TazUOHost.Quit();
        public static void PressEscape() => TazUOHost.PressEscape();
        /// <summary>Where the on-screen keyboard ends, in pixels from the bottom. Null while there is none.</summary>
        public static float? KeyboardTop => TazUOHost.KeyboardTop;

        /// <summary>The height of the arrow keys above the keyboard, in pixels, or 0 without them.</summary>
        public static float BarOverKeyboard { set => TazUOHost.BarOverKeyboard = value; }

        /// <summary>One step right or down in the text being typed, or left or up if negative.</summary>
        public static void MoveTextCursor(int right, int down) => TazUOHost.MoveTextCursor(right, down);

        public static void HoldKeys(bool ctrl, bool alt, bool shift) => TazUOHost.HoldKeys(ctrl, alt, shift);

        /// <summary>Tells TazUO where MobileUO's joystick is, in Unity's pixels, and how far it is pushed. Null for no joystick. A controller's stick uses its dead zone and run threshold too.</summary>
        public static void UseJoystick(Vector2? centre, Vector2 push, float deadZone, float runFrom)
        {
            // Off the screen there is nothing to cover, and it is never pushed
            TouchSettings.AppJoystick = centre is { } at ? new Vector2(at.x, Screen.height - at.y) : new Vector2(-1, -1);
            TouchSettings.AppPush = centre == null ? Vector2.zero : push;
            TouchSettings.RunFrom = runFrom;
            TouchSettings.ControllerDeadZone = deadZone;
        }

        /// <summary>TazUO's list of windows, which has a page for the app's own settings.</summary>
        public static bool IsMenuOpen => AppMenu.IsOpen;
        public static void OpenMenu() => AppMenu.Open();
        public static void ClearMenu() => AppMenu.Clear();
        public static void AddMenuHeader(string title) => AppMenu.AddHeader(title);
        public static void AddMenuButton(string label, Action pressed, Func<bool> isShown = null) => AppMenu.AddButton(label, pressed, isShown);
        public static void AddMenuOption(OptionEnumView option, Func<bool> isShown = null) =>
            AppMenu.AddOption(option.Label, () => option.ValueText, option.UpdateValue, option.Unavailable, isShown);

        /// <summary>Whether TazUO left a crash report, now or the last time the app ran.</summary>
        public static bool HasCrashReport
        {
            get
            {
                CrashReports.Prepare();
                return CrashReports.Any;
            }
        }

        /// <summary>Puts the crash report on the clipboard. Returns false if it can't be read.</summary>
        public static bool CopyCrashReport()
        {
            string report = HasCrashReport ? CrashReports.Read() : null;

            if (string.IsNullOrEmpty(report))
                return false;

            GUIUtility.systemCopyBuffer = report;
            return true;
        }

        /// <summary>Lets the player choose where to save the crash report.</summary>
        public static void SaveCrashReport()
        {
            if (HasCrashReport)
                NativeFilePicker.ExportFile(CrashReports.FilePath, saved => Debug.Log(saved ? "Saved the crash report" : "Didn't save the crash report"));
        }

        private static void Connect()
        {
            if (_connected)
                return;

            _connected = true;

            // Found comfortable on an iPad. Until the player picks one, tablets start with it.
            if (Application.isMobilePlatform && HasRoomAroundGame && !PlayerPrefs.HasKey(nameof(UserPreferences.ScaleSize)))
                UserPreferences.ScaleSize.CurrentValue = (int) PreferenceEnums.ScaleSizes.OneHalf;

            Apply(UserPreferences.ScaleSize, value => TazUOHost.ViewScale = value / 100f);
            Apply(UserPreferences.JoystickCancelsFollow, value => TouchSettings.JoystickCancelsFollow = value != 0);
            Apply(UserPreferences.DisableTouchscreenKeyboardOnMobile, value => TazUOHost.NoScreenKeyboard = value != 0);
            TouchSettings.DeadZone = 0.01f; // MobileUO's joystick has its own

            // Not at the start: TazUO remembers the size itself, and the player may have dragged the corner since
            UserPreferences.GameViewSize.ValueChanged += value => TazUOHost.ResizeGameView(value / 100f);

            TazUOHost.IsCovered = IsCovered;
            // iOS goes by its own names for kinds of files, and Android by the others
            TazUOHost.PickFile = done => NativeFilePicker.PickFile(path => done(path), "public.text", "public.zip-archive", "text/*", "application/zip");
        }

        private static void Apply(UserPreferences.IntPreference preference, Action<int> use)
        {
            preference.ValueChanged += use;
            use(preference.CurrentValue);
        }

        private static bool IsCovered(Vector2 point)
        {
            if (MobileOverlay.ConsoleVisible)
                return true;

            if (EventSystem.current == null)
                return false;

            Hits.Clear();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, Hits);
            return Hits.Count > 0;
        }
    }
}
