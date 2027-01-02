// MobileUO: the one door between Unity scripts and TazUO. Everything else in the DLL is internal to it.

using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Runtime.CompilerServices;
using System.Threading;
using ClassicUO.Game;
using ClassicUO.Game.Managers.Hotkeys;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Scenes;
using ClassicUO.Game.UI;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Game.UI.MyraWindows;
using ClassicUO.Configuration;
using ClassicUO.Game.Managers.SpellVisualRange;
using ClassicUO.Utility;
using ClassicUO.Utility.Logging;
using UnityEngine;

namespace ClassicUO
{
    public sealed class TazUOOptions
    {
        public string UoFolder;
        public string ClientVersion;
        public string ServerAddress;
        public ushort ServerPort = 2593;
        public bool UseEncryption;

        /// <summary>Joystick, gestures and a game window that fills the screen.</summary>
        public bool TouchControls = Application.isMobilePlatform;
    }

    public static class TazUOHost
    {
        private const float UnitsPerInch = 170; // an iPhone 17 Pro shows about 195
        private const float UsualScale = 1.25f; // MobileUO's own default for its View Scale
        private const int ScriptTime = 8; // milliseconds of a frame, of the 16 there are, until which scripts are answered
        private const int RoomyHeight = 700; // from here a game window smaller than the screen makes sense

        // Only EventSink itself can clear its event otherwise
        private static readonly FieldInfo SkillListeners = typeof(EventSink).GetField(nameof(EventSink.SkillValueChangedEvent), BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new MissingFieldException(nameof(EventSink), nameof(EventSink.SkillValueChangedEvent));

        private static readonly FieldInfo ItemDatabaseOpened = ItemDatabaseField("_initialized");
        private static readonly FieldInfo ItemDatabaseClosed = ItemDatabaseField("_disposed");

        private static FieldInfo ItemDatabaseField(string name) =>
            typeof(ItemDatabaseManager).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new MissingFieldException(nameof(ItemDatabaseManager), name);

        // Only CustomServerSettings itself can turn this off otherwise
        private static readonly MethodInfo UseCustomAnimations = typeof(Assets.CustomServerSettings)
            .GetProperty(nameof(Assets.CustomServerSettings.HasCustomAnimPath))?.GetSetMethod(true)
            ?? throw new MissingMemberException(nameof(Assets.CustomServerSettings), nameof(Assets.CustomServerSettings.HasCustomAnimPath));

        private static readonly FieldInfo AnimationAtlas = AtlasField(typeof(Renderer.Animations.Animations));
        private static readonly FieldInfo ArtAtlas = AtlasField(typeof(Renderer.Arts.Art));
        private static readonly FieldInfo GumpAtlas = AtlasField(typeof(Renderer.Gumps.Gump));
        private static readonly FieldInfo LandAtlas = AtlasField(typeof(Renderer.Texmaps.Texmap));
        private static readonly FieldInfo LightAtlas = AtlasField(typeof(Renderer.Lights.Light));

        private static FieldInfo AtlasField(Type owner) =>
            owner.GetField("_atlas", BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new MissingFieldException(owner.Name, "_atlas");

        private static UnityInput _input;
        private static float? _newGameViewSize;
        private static Microsoft.Xna.Framework.Point _lastScreen;
        private static Microsoft.Xna.Framework.Point _loginOffset;
        private static readonly ConditionalWeakTable<IGui, object> Placed = new ConditionalWeakTable<IGui, object>();

        public static bool IsRunning => Client.Game != null;

        /// <summary>The View Scale of MobileUO's menu: 1.25 is the usual size.</summary>
        public static float ViewScale { get; set; } = UsualScale;

        /// <summary>Whether the screen is large enough for a game view smaller than itself, such as a tablet's.</summary>
        public static bool HasRoomAroundGame => Screen.height / (UnscaledSize * UsualScale) >= RoomyHeight;

        /// <summary>Gives the game view a part of the screen, from 0 to 1. The player can still drag its corner.</summary>
        public static void ResizeGameView(float part) => _newGameViewSize = Mathf.Clamp01(part);

        /// <summary>Says whether something of Unity's, such as a menu, is at a point. Touches there aren't TazUO's. From the bottom left.</summary>
        public static Func<Vector2, bool> IsCovered { get; set; }

        /// <summary>
        /// Lets the player pick a file from the phone's storage, and is given its path, or null if they didn't. The app sets this,
        /// because the DLL can't use its plugins.
        /// </summary>
        public static Action<Action<string>> PickFile { get; set; }

        /// <summary>Keeps the on-screen keyboard closed, for players who have a real one.</summary>
        public static bool NoScreenKeyboard { get; set; }

        /// <summary>Where the on-screen keyboard ends, in pixels from the bottom. Null while there is none.</summary>
        public static float? KeyboardTop => _input?.KeyboardTop;

        /// <summary>The height of the app's own bar right above the on-screen keyboard, in pixels. What is typed in stays clear of it.</summary>
        public static float BarOverKeyboard { get; set; }

        /// <summary>Whether a character is in the world, and whether the login screen waits for a name and password.</summary>
        public static bool IsInGame => Client.Game?.Scene is GameScene;
        public static bool IsAtLogin => Client.Game?.Scene is LoginScene { CurrentLoginStep: LoginSteps.Main };

        /// <summary>Whether there is room for the joystick now. A window may be over it.</summary>
        public static bool ShowsJoystick => TouchInput.StickVisible;

        /// <summary>What the app's own buttons for these keys hold down.</summary>
        public static void HoldKeys(bool ctrl, bool alt, bool shift) => _input?.Hold(ctrl, alt, shift);

        public static void PressEscape() => _input?.PressKey(SDL3.SDL.SDL_Keycode.SDLK_ESCAPE);

        /// <summary>Moves the cursor in the text that the on-screen keyboard types: one step right or down, or left or up if negative.</summary>
        public static void MoveTextCursor(int right, int down) => _input?.PressArrow(
            right < 0 ? SDL3.SDL.SDL_Keycode.SDLK_LEFT : right > 0 ? SDL3.SDL.SDL_Keycode.SDLK_RIGHT
            : down < 0 ? SDL3.SDL.SDL_Keycode.SDLK_UP : SDL3.SDL.SDL_Keycode.SDLK_DOWN);

        /// <summary>Presses the arrow on the login screen.</summary>
        public static void LogIn()
        {
            if (!IsAtLogin)
                return;

            using (new DesktopThreading())
                UIManager.GetGump<ClassicUO.Game.UI.Gumps.Login.LoginGump>()?.OnButtonClick(0); // the first of its Buttons, NextArrow
        }

        /// <summary>Closes TazUO from the login screen, as its own Quit button does. Some shards' screens have none.</summary>
        public static void Quit()
        {
            if (!IsAtLogin)
                return;

            using (new DesktopThreading())
                Client.Game.Exit();
        }

        /// <summary>For tests: opens a window with basic Myra widgets, its list scrolled by some pixels.</summary>
        public static void ShowMyraTestWindow(int scroll = 0)
        {
            using (new DesktopThreading())
                ClassicUO.Game.UI.MyraWindows.MyraTestWindow.Show(scroll);
        }

        public static void CloseMyraTestWindow() => ClassicUO.Game.UI.MyraWindows.MyraTestWindow.Close();

        /// <summary>For tests: what the Myra test window's controls hold now.</summary>
        public static string DescribeMyraTestWindow() => ClassicUO.Game.UI.MyraWindows.MyraTestWindow.Describe();

        /// <summary>For tests: where one of its controls is, in TazUO's coordinates.</summary>
        public static Rect FindInMyraTestWindow(string part)
        {
            Microsoft.Xna.Framework.Rectangle found = ClassicUO.Game.UI.MyraWindows.MyraTestWindow.Find(part);
            return new Rect(found.X, found.Y, found.Width, found.Height);
        }

        /// <summary>For tests: goes through TazUO's "options" or "assistant" window, or its smaller ones with "window". See <see cref="WindowTour.Run"/> for the commands.</summary>
        public static string Tour(string window, string command)
        {
            using (new DesktopThreading())
                return WindowTour.Run(window, command);
        }

        /// <summary>For tests: where something is in a window or menu, by its text. See <see cref="WindowTour.Find"/>.</summary>
        public static Rect FindText(string text)
        {
            using (new DesktopThreading())
            {
                Microsoft.Xna.Framework.Rectangle found = WindowTour.Find(text);
                return new Rect(found.X, found.Y - _input.Lift / Client.Game.RenderScale, found.Width, found.Height); // as Finger takes it
            }
        }

        /// <summary>The FPS Cap in TazUO's options, for the app to apply.</summary>
        public static int FrameRate => Settings.GlobalSettings?.FPS ?? 60;

        internal static Action<Action<string>> PickScript => PickFile == null ? null : done => PickFile(path =>
        {
            using (new DesktopThreading())
                done(path);
        });

        /// <summary>How much of the screen's height the on-screen keyboard leaves to a window, in TazUO's units.</summary>
        internal static int HeightFor(IGui window) => _input?.HeightFor(window) ?? ScaleHelper.LogicalWindowHeight;

        internal static bool IsTouch => _input?.Touch != null;

        /// <summary>How far from the screen's edge a finger can start a drag without the system taking it: half an inch.</summary>
        internal static int EdgeClearance => (int)((Screen.dpi > 0 ? Screen.dpi * 0.5f : Screen.height * 0.08f) / Client.Game.RenderScale);

        /// <summary>For tests and logs, such as "LoginScene, Main".</summary>
        public static string Status => Client.Game?.Scene switch
        {
            null => "Not running",
            LoginScene login => $"LoginScene, {login.CurrentLoginStep}",
            Scene scene => scene.GetType().Name
        };

        /// <summary>Put there when the app is built, see iOSPython.cs and AndroidPython.cs. Scripts say so if it is missing.</summary>
        private static void FindPython()
        {
            if (Application.platform != RuntimePlatform.Android)
            {
                LegionScripting.Python.UseFolder(Path.Combine(Path.GetDirectoryName(Application.dataPath), "python"));
                return;
            }

            // Android only loads libraries from the app's private storage, which Unity's persistentDataPath usually isn't.
            // This part of it is left out of backups.
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            using var storage = activity.Call<AndroidJavaObject>("getNoBackupFilesDir");
            LegionScripting.Python.UseApk(Application.dataPath, storage.Call<string>("getAbsolutePath"));
        }

        /// <summary>Starts TazUO and returns once its first screen has loaded. Set AppPaths.WritableRoot first.</summary>
        public static void Start(TazUOOptions options)
        {
            // Copying with a real keyboard in a Myra text box: its own way to the clipboard is for a Mac or a PC
            TextCopy.Clipboard.UseLocalClipboard = true;

            FindPython();

            if (IsRunning)
                throw new InvalidOperationException("TazUO is already running.");

            CrashReports.Prepare();

            var args = new System.Collections.Generic.List<string>
            {
                "-uopath", options.UoFolder,
                "-clientversion", options.ClientVersion,
                "-port", options.ServerPort.ToString(),
                "-encryption", options.UseEncryption ? "1" : "0"
            };

            if (!string.IsNullOrWhiteSpace(options.ServerAddress))
                args.AddRange(new[] { "-ip", options.ServerAddress });

            if (_stopped)
                LastCharacterManager.Load(); // it reads this once

            ClassicUO.IO.MMFileReader.CloseAll(); // of a start that failed
            ForgetCustomAnimations();
            string error = null;
            Action<string, string> remember = (_, message) => error ??= message;
            SDL3.SDL.MessageBoxShown += remember;

            try
            {
                using (new DesktopThreading())
                    Bootstrap.Boot(null, args.ToArray());
            }
            finally
            {
                SDL3.SDL.MessageBoxShown -= remember;
            }

            if (!IsRunning)
                throw new InvalidOperationException(error ?? "TazUO did not start.");

            // Leaves the pointer to the system, and phones have none to show
            Settings.GlobalSettings.RunMouseInASeparateThread = Application.isMobilePlatform;
            _input = new UnityInput(options.TouchControls);
            BagTree.Listen();
        }

        /// <summary>Runs one frame. Returns false once TazUO has closed.</summary>
        public static bool Tick(float seconds)
        {
            if (!IsRunning)
                return false;

            using var threading = new DesktopThreading();
            long started = Stopwatch.GetTimestamp();
            Environment.Busy.Start();

            try
            {
                _input.Send();
                Client.Game.Tick(seconds, FitScreen);
                ServeScripts(started + ScriptTime * Stopwatch.Frequency / 1000);
            }
            catch (TazUOExitException e)
            {
                Log.Trace(e.Message);
                Stop();
                return false;
            }
            finally
            {
                Environment.Busy.Stop();
            }

            if (!Client.Game.HasExited)
                return true;

            Stop();
            return false;
        }

        /// <summary>
        /// A script waits for the game at each call it makes. On a desktop TazUO answers them in the time between two frames,
        /// which Unity keeps for itself, so a script would get only a few answers in a frame. This goes on answering until the
        /// frame has taken so long, or no script has asked for anything for a moment.
        /// </summary>
        private static void ServeScripts(long deadline)
        {
            if (LegionScripting.LegionScripting.RunningScripts.Count == 0)
                return;

            long patience = Stopwatch.Frequency / 5000; // 0.2 ms
            long asked = Stopwatch.GetTimestamp();

            for (long now = asked; now < deadline && now - asked < patience; now = Stopwatch.GetTimestamp())
            {
                if (MainThreadQueue.Count == 0)
                {
                    Thread.SpinWait(20); // a sleep could take longer than there is
                    continue;
                }

                MainThreadQueue.ProcessQueue();
                asked = Stopwatch.GetTimestamp();
            }
        }

        /// <summary>Copies the last frame to the screen, or to a texture.</summary>
        public static void Present(RenderTexture destination = null)
        {
            if (IsRunning)
                Client.Game.GraphicsDevice.Present(destination, _input.Lift);
        }

        public static void FocusChanged(bool focused)
        {
            if (!IsRunning)
                return;

            using var threading = new DesktopThreading();
            Client.Game.IsActive = focused;
            _input.FocusChanged(focused);

            if (!focused)
                SaveProgress();
            else
                ScriptManagerWindow.Instance?.Refresh(); // scripts may have been added in the Files app
        }

        /// <summary>
        /// TazUO saves when the player logs out. Phones close an app in the background without telling it, so
        /// save what the player would miss each time it goes there.
        /// </summary>
        private static void SaveProgress()
        {
            World world = World.Instance;
            Profile profile = ProfileManager.CurrentProfile;

            if (!(Client.Game.Scene is GameScene scene) || profile == null || world?.Player == null || !world.InGame)
                return;

            try
            {
                TouchWindows.FinishTyping();
                profile.DefaultScale = scene.Camera.Zoom;
                profile.GameWindowPosition = new Microsoft.Xna.Framework.Point(scene.Camera.Bounds.X, scene.Camera.Bounds.Y);
                profile.GameWindowSize = new Microsoft.Xna.Framework.Point(scene.Camera.Bounds.Width, scene.Camera.Bounds.Height);
                UIManager.GetGump<WorldMapGump>()?.SaveSettings();
                profile.Save(world, ProfileManager.ProfilePath);
                world.Macros.Save();
                world.InfoBars.Save();
                HotKeys.Save();
                NameOverHeadManager.Save();

                // For the pictures on the character screen
                LastEquipmentManager.Save(world.Player.GetEquippedItems(), profile.ServerName, world.Player.Name, profile.Username,
                    world.Player.Graphic, world.Player.Hue, world.Player.IsFemale);

                // Not through ProfileManager, whose methods may also let go of them
                ProfileManager.GlobalSettings?.Save();
                ProfileManager.ServerSettings?.Save();
                ProfileManager.AccountSettings?.Save();
                Settings.GlobalSettings.Save(); // the frame rate and login music. TazUO writes these when it closes
                SaveAgents();
            }
            catch (Exception e)
            {
                Log.Error("Couldn't save before going to the background: " + e);
            }
        }

        // What the Assistant and some lists only write when the player logs out. TazUO's own methods for that also let go
        // of them, so take the part that saves.
        private static void SaveAgents()
        {
            AutoLootManager.Instance.Save();
            ScavengerManager.Instance.Save();
            OrganizerAgent.Instance?.Save();
            BuySellAgent shop = BuySellAgent.Instance;

            if (shop.SellConfigs != null)
                FileSystemHelper.WriteAllTextSafe(Path.Combine(ProfileManager.ProfilePath, "SellAgentConfig.json"),
                    JsonSerializer.Serialize(shop.SellConfigs, BuySellAgentJsonContext.Default.ListBuySellItemConfig));

            if (shop.BuyConfigs != null)
                FileSystemHelper.WriteAllTextSafe(Path.Combine(ProfileManager.ProfilePath, "BuyAgentConfig.json"),
                    JsonSerializer.Serialize(shop.BuyConfigs, BuySellAgentJsonContext.Default.ListBuySellItemConfig));

            GraphicsReplacement.Save();
            JournalFilterManager.Instance.Save(false);
            SpellVisualRangeManager.Instance.Save();
            GridHighlightsConfig.Current.Save();
            CooldownBarsConfig.Current.Save();
            TooltipOverridesConfig.Current.Char.Save();
            TooltipOverridesConfig.Current.Account.Save();
            TooltipOverridesConfig.Current.Server.Save();
            TooltipOverridesConfig.Current.Global.Save();
            GridContainerSaveData.Instance.Save();
            TileMarkerManager.Instance.Save();
            LegionScripting.LegionScripting.LScriptSettings?.Save(); // which scripts start by themselves
        }

        public static void Stop()
        {
            if (!IsRunning)
                return;

            using var threading = new DesktopThreading();
            UltimaOnline uo = Client.Game.UO; // gone after this
            Client.Stop();
            _input = null;
            _newGameViewSize = null;
            _lastScreen = default;
            ForgetServer();
            FreeTextures(uo);

            // A second set of files doesn't fit in the addresses iOS gives an app, which then crashed or froze on entering the world again
            ClassicUO.IO.MMFileReader.CloseAll();
        }

        /// <summary>TazUO leaves its large textures to the end of its process. These five are all that have any.</summary>
        private static void FreeTextures(UltimaOnline uo)
        {
            Free(AnimationAtlas, uo?.Animations);
            Free(ArtAtlas, uo?.Arts);
            Free(GumpAtlas, uo?.Gumps);
            Free(LandAtlas, uo?.Texmaps);
            Free(LightAtlas, uo?.Lights);

            static void Free(FieldInfo field, object owner)
            {
                if (owner != null && field.GetValue(owner) is Renderer.TextureAtlas { TexturesCount: > 0 } atlas) // can't dispose an empty one
                    atlas.Dispose();
            }
        }

        /// <summary>
        /// On a desktop TazUO closes with its window. Here the player can go on to another server, which has a folder of its own.
        /// So let go of what TazUO would otherwise keep from this one and save to the other.
        /// </summary>
        private static void ForgetServer()
        {
            Settings.GlobalSettings = new Settings(); // a server without settings yet would be given this one's, with the account
            SkillListeners.SetValue(null, null); // players never stop listening, and would show skill bars in a world that is gone
            TileMarkerManager.Reset();
            FriendliesSQLManager.Instance.Dispose();
            GumpPositionSQLManager.Instance.Dispose();
            ItemDatabaseOpened.SetValue(ItemDatabaseManager.Instance, false); // or the next server's would get no tables
            ItemDatabaseClosed.SetValue(ItemDatabaseManager.Instance, false); // or the next quit wouldn't save its last items
            LegionScripting.PersistentVars.ResetForTesting(); // closes it; the next use opens the next server's
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); // these hold the files open
            _stopped = true;
        }

        /// <summary>
        /// For Eventine, TazUO takes animations from a folder of that server's own, and never stops doing so. The next server would
        /// get them too, with its own list of bodies, so creatures looked like others. Before each start, as one that failed may
        /// have turned it on. TazUO turns it on again while it starts, if the server is Eventine.
        /// </summary>
        private static void ForgetCustomAnimations() => UseCustomAnimations.Invoke(null, new object[] { false });

        private static bool _stopped;

        /// <summary>
        /// Unity sends the rest of every async method back to the main thread. TazUO was written without
        /// that and waits for some of them on the main thread, which would freeze the game for good.
        /// </summary>
        private readonly struct DesktopThreading : IDisposable
        {
            private readonly SynchronizationContext _unity;

            public DesktopThreading()
            {
                _unity = SynchronizationContext.Current;
                SynchronizationContext.SetSynchronizationContext(null);
            }

            public void Dispose() => SynchronizationContext.SetSynchronizationContext(_unity);
        }

        /// <summary>For automated tests: taps a point in TazUO's own coordinates, 640 by 480 on the login screen.</summary>
        public static void Tap(int x, int y)
        {
            Microsoft.Xna.Framework.Point offset = Client.Game.Scene is LoginScene ? _loginOffset : default;
            _input.Tap((int)((x + offset.X) * Client.Game.RenderScale), (int)((y + offset.Y) * Client.Game.RenderScale));
        }

        /// <summary>For automated tests: what TazUO has asked to hear, and what footsteps depend on.</summary>
        public static string DescribeSounds()
        {
            var player = World.Instance?.Player;
            return $"player 0x{player?.Graphic:X} human {player?.IsHuman} hidden {player?.IsHidden} flying {player?.IsFlying} mounted {player?.IsMounted}, "
                + $"setting {ProfileManager.GlobalSettings?.EnableFootstepsSound}, played: {string.Join(", ", Client.Game.Audio.LastPlayedSounds.GetItems())}";
        }

        /// <summary>For automated tests: "play name.py", "stop name.py", "reload", or "status" for what every script is doing.</summary>
        public static string Script(string command)
        {
            using var threading = new DesktopThreading();
            string[] words = command.Split(new[] { ' ' }, 2);
            LegionScripting.ScriptFile script = words.Length < 2 ? null : LegionScripting.LegionScripting.LoadedScripts.Find(s => s.FileName == words[1])
                ?? throw new ArgumentException($"There is no script {words[1]}");

            switch (words[0])
            {
                case "play": LegionScripting.LegionScripting.PlayScript(script); break;
                case "stop": LegionScripting.LegionScripting.StopScript(script); break;
                case "reload": LegionScripting.LegionScripting.LoadScriptsFromFile(); break;
            }

            return string.Join(", ", LegionScripting.LegionScripting.LoadedScripts.FindAll(s => s.IsPlaying || s.IsZombie)
                .ConvertAll(s => s.FileName + (s.IsPlaying ? " running" : " left behind"))) is { Length: > 0 } busy ? busy : "none";
        }

        /// <summary>For automated tests.</summary>
        public static void Type(string text, bool pressReturn = false) => _input?.Type(text, pressReturn);

        /// <summary>For automated tests: puts a finger down at, or moves it to, a point in TazUO's coordinates.</summary>
        public static void Finger(int id, int x, int y, bool lifted = false) =>
            _input.Touch.Script(id, new Vector2(x, y) * Client.Game.RenderScale, lifted);

        /// <summary>For automated tests: pushes the joystick, from -1 to 1 with up positive, until pushed to 0, 0.</summary>
        public static void PushStick(float x, float y) =>
            _input.Touch.Script(99, TouchInput.StickCentre + new Vector2(x, -y) * TouchInput.StickRadius, x == 0 && y == 0);

        /// <summary>
        /// For automated tests: pushes a controller's left stick, from -1 to 1 with up positive, or stands for a controller that
        /// was disconnected at that push. It stays so until called again.
        /// </summary>
        public static void PushController(float x, float y, bool connected = true) =>
            ControllerStick.Scripted = (new Vector2(x, y), connected);

        /// <summary>For automated tests: holds a controller's buttons, such as "LT + Y", until called again. Empty for none.</summary>
        public static void HoldController(string buttons) => ControllerButtons.Scripted = ControllerButtons.Parse(buttons);

        /// <summary>For automated tests.</summary>
        public static string Position => World.Instance?.Player is { } player ? $"{player.X},{player.Y}" : "none";

        /// <summary>Where to draw the joystick, in pixels from the top left. False while there is none.</summary>
        public static bool TryGetJoystick(out Vector2 centre, out float radius, out Vector2 knob)
        {
            centre = TouchInput.StickCentre;
            radius = TouchInput.StickRadius;
            knob = default;

            if (_input?.Touch == null || !TouchInput.StickVisible)
                return false;

            knob = centre + new Vector2(_input.Touch.Stick.x, -_input.Touch.Stick.y) * radius;
            return true;
        }

        /// <summary>
        /// The login screen is a fixed 640 by 480, far too small to touch on a phone. In the game, things are drawn
        /// slightly smaller than that on a phone. A tablet draws them about as large as a phone does, in inches, and
        /// has room for more of them. The menu's View Scale goes on top. TazUO needs room for 640 by 480 either way.
        /// </summary>
        private static void FitScreen()
        {
            bool login = Client.Game.Scene is LoginScene;
            float fits = Mathf.Min(Screen.width / 640f, Screen.height / 480f);
            float scale = login ? fits : ProfileManager.GlobalSettings.GlobalScale;

            if (!login && _input.Touch != null)
                scale = Mathf.Min(fits, Mathf.Max(0.75f, UnscaledSize * ViewScale));

            scale = Mathf.Clamp(scale, Client.Game.MinRenderScale, Client.Game.MaxRenderScale);

            if (Mathf.Abs(scale - Client.Game.RenderScale) > 0.001f)
                Client.Game.SetScale(scale);

            int lift = login ? 0 : Math.Max(0, _input.HiddenByKeyboard ?? 0);

            // A press elsewhere closes the keyboard. What was pressed must stay under the finger until it lets go.
            if (lift > _input.Lift || !_input.Pressed)
                _input.Lift = lift;

            if (login)
            {
                _lastScreen = default;
                CentreLoginScreen();
            }
            else if (_input.Touch != null)
            {
                FillScreen();
            }
        }

        /// <summary>Pixels for each of TazUO's units at a View Scale of 1. MobileUO uses the first of the two.</summary>
        private static float UnscaledSize
        {
            get
            {
                float size = Mathf.Min(Screen.width / 640f, Screen.height / 480f) * 0.75f;
                return Screen.dpi > 0 ? Mathf.Min(size, Screen.dpi / (UnitsPerInch * UsualScale)) : size;
            }
        }

        /// <summary>
        /// A phone has no room for a game window inside the window. On a tablet the game window starts as large as
        /// the screen, and the player can make it smaller from the menu or by its corner, and move it by its edge.
        /// </summary>
        private static void FillScreen()
        {
            Profile profile = ProfileManager.CurrentProfile;
            WorldViewportGump viewport = WorldViewportGump.Instance;

            if (profile == null || viewport == null || viewport.IsDisposed)
                return;

            var screen = new Microsoft.Xna.Framework.Rectangle(0, 0, ScaleHelper.LogicalWindowWidth, ScaleHelper.LogicalWindowHeight);

            FitShop(profile, screen.Height);

            if (HasRoomAroundGame)
            {
                PlaceGameView(profile, viewport, screen);
                return;
            }

            if (profile.GameWindowFullSize && Client.Game.Scene.Camera.Bounds == screen)
                return;

            profile.GameWindowFullSize = true;
            profile.DisableAutoMove = true; // as MobileUO does: a finger can't hold the right button
            viewport.ResizeGameWindow(new Microsoft.Xna.Framework.Point(screen.Width, screen.Height));
            viewport.SetGameWindowPosition(Microsoft.Xna.Framework.Point.Zero);
        }

        private static void PlaceGameView(Profile profile, WorldViewportGump viewport, Microsoft.Xna.Framework.Rectangle screen)
        {
            Microsoft.Xna.Framework.Rectangle game = Client.Game.Scene.Camera.Bounds;

            // DisableAutoMove is off only in a profile that was never used here. Full size has no corner to
            // drag.
            if (profile.GameWindowFullSize || !profile.DisableAutoMove)
                _newGameViewSize ??= 1;

            var last = _lastScreen;
            _lastScreen = new Microsoft.Xna.Framework.Point(screen.Width, screen.Height);

            if (_newGameViewSize is float part)
                game = new Microsoft.Xna.Framework.Rectangle(0, 0, (int)(screen.Width * part), (int)(screen.Height * part));
            else if (last != default && last != _lastScreen) // keep its part of the screen when the scale changes
                game = new Microsoft.Xna.Framework.Rectangle(game.X * screen.Width / last.X, game.Y * screen.Height / last.Y,
                    game.Width * screen.Width / last.X, game.Height * screen.Height / last.Y);
            else if (game.Right <= screen.Width && game.Bottom <= screen.Height)
                return;

            _newGameViewSize = null;
            profile.GameWindowFullSize = false;
            profile.DisableAutoMove = true;

            const int Border = WorldViewportGump.BORDER_WIDTH;
            Microsoft.Xna.Framework.Point size = viewport.ResizeGameWindow(new Microsoft.Xna.Framework.Point(game.Width, game.Height));
            viewport.SetGameWindowPosition(new Microsoft.Xna.Framework.Point(
                Mathf.Clamp(game.X - Border, 0, Math.Max(0, screen.Width - size.X - Border * 2)),
                Mathf.Clamp(game.Y - Border, 0, Math.Max(0, screen.Height - size.Y - Border * 2))));
        }

        /// <summary>The vendor window's usual height puts its Accept button below the edge of a phone's screen.</summary>
        private static void FitShop(Profile profile, int screenHeight)
        {
            const int Top = 5, Ends = 180, Expander = 15; // where TazUO opens it, and the parts that don't stretch

            int left = Client.Game.UO.Gumps.GetGump(0x0870).UV.Height;
            int right = Client.Game.UO.Gumps.GetGump(0x0871).UV.Height;
            int smallest = left - Ends;

            int room = screenHeight - Top;
            int forLeft = room - Ends - Expander;
            int forRight = room - (left / 2 - 32) - right + smallest;
            int tallest = Math.Max(smallest, Math.Min(forLeft, forRight));

            if (profile.VendorGumpHeight > tallest)
                profile.VendorGumpHeight = tallest;
        }

        /// <summary>On desktop the window shrinks to fit the login screen. A phone's can't, so centre it instead.</summary>
        private static void CentreLoginScreen()
        {
            var offset = new Microsoft.Xna.Framework.Point(
                Math.Max(0, (ScaleHelper.LogicalWindowWidth - 640) / 2), Math.Max(0, (ScaleHelper.LogicalWindowHeight - 480) / 2));

            // Lift the screen just enough to show the box being typed in above the keyboard
            if (_input.HiddenByKeyboard is int hidden)
                offset.Y = Math.Min(offset.Y, _loginOffset.Y - (int)(hidden / Client.Game.RenderScale));

            foreach (IGui gump in UIManager.Gumps)
            {
                // Others, such as message boxes, find their own place
                if (gump.GetType().Namespace != "ClassicUO.Game.UI.Gumps.Login")
                    continue;

                bool isNew = !Placed.TryGetValue(gump, out _);
                Microsoft.Xna.Framework.Point move = isNew ? offset : offset - _loginOffset;

                if (isNew)
                    Placed.Add(gump, null);

                if (move != default)
                    gump.Location += move;
            }

            _loginOffset = offset;
        }
    }
}
