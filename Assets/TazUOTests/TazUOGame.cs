using System;
using System.Collections;
using System.IO;
using System.Linq;
using ClassicUO;
using UnityEngine;
using Environment = System.Environment;
using Time = UnityEngine.Time;

namespace MobileUO.TazUOTests
{
    /// <summary>
    /// Press Play in TazUOGame.unity to run TazUO. Sits on the camera, which shows each finished frame.
    /// Command line, all optional: -uoPath, -uoVersion, -uoServer, -uoPort, and -uoScript, which runs
    /// steps and quits: "wait 2;tap 433 357;type test;shot login.png". Taps are in TazUO's coordinates.
    /// Phones don't pass a command line on, so each can also be an environment variable: uoServer, uoScript and so on.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class TazUOGame : MonoBehaviour
    {
        [Tooltip("Folder holding tiledata.mul. Empty: first matching folder in the app's data folder.")]
        public string uoPath;
        public string clientVersion = "7.0.9.0";
        [Tooltip("Address of the shard to log in to.")]
        public string server = "127.0.0.1";
        public int port = 2593;
        public bool useEncryption;
        [Tooltip("Joystick and gestures. Always on for phones.")]
        public bool touchControls = true;

        [Header("MobileUO's menu")]
        [SerializeField] private Sprite menuIcon;
        [SerializeField] private OptionEnumView menuRow;
        [SerializeField] private UnityEngine.UI.Text menuHeader;

        private string _message = "Starting TazUO...";
        private bool _running;

        private IEnumerator Start()
        {
            // TazUO creates textures through this; it must exist first.
            if (!UnityMainThreadDispatcher.Exists())
                new GameObject("Main thread dispatcher").AddComponent<UnityMainThreadDispatcher>();

            Application.targetFrameRate = 60;
            Debug.developerConsoleEnabled = false; // MobileUO's own console shows errors
            UserPreferences.Initialize();
            TazUOMenu.Create(menuIcon, menuRow, menuHeader);
#if UNITY_IOS
            // A swipe from an edge goes to the game first; the system only gets the second one
            UnityEngine.iOS.Device.deferSystemGesturesMode = UnityEngine.iOS.SystemGestureDeferMode.All;
#endif
            yield return null;
            yield return null;

            try
            {
                // Kept apart from the real app data so a test never touches the player's files.
                string root = Path.Combine(Application.persistentDataPath, "TazUOTest");
                Directory.CreateDirectory(root);
                AppPaths.WritableRoot = root;

                float began = Time.realtimeSinceStartup;
                TazUOHost.Start(new TazUOOptions
                {
                    UoFolder = Argument("-uoPath") ?? (string.IsNullOrWhiteSpace(uoPath) ? FindUoFolder() : uoPath),
                    ClientVersion = Argument("-uoVersion") ?? clientVersion,
                    ServerAddress = Argument("-uoServer") ?? server,
                    ServerPort = ushort.Parse(Argument("-uoPort") ?? port.ToString()),
                    UseEncryption = useEncryption,
                    TouchControls = touchControls || Argument("-uoTouch") != null || Application.isMobilePlatform
                });

                Debug.Log($"[TazUO test] started in {Time.realtimeSinceStartup - began:0.00} s, {TazUOHost.Status}");
                _message = null;
                _running = true;
            }
            catch (Exception e)
            {
                Fail(e);
            }

            string script = Argument("-uoScript");

            if (script == null)
                yield break;

            foreach (string step in script.Split(';'))
            {
                if (!_running)
                    break;

                string[] words = step.Trim().Split(new[] { ' ' }, 2);

                switch (words[0])
                {
                    case "wait":
                        yield return new WaitForSecondsRealtime(float.Parse(words[1]));
                        break;
                    case "tap":
                        string[] point = words[1].Split(' ');
                        TazUOHost.Tap(int.Parse(point[0]), int.Parse(point[1]));
                        yield return new WaitForSecondsRealtime(0.5f);
                        break;
                    // "finger 0 400 300" puts it down or moves it, "finger 0 400 300 up" lifts it
                    case "finger":
                        string[] finger = words[1].Split(' ');
                        TazUOHost.Finger(int.Parse(finger[0]), int.Parse(finger[1]), int.Parse(finger[2]), finger.Length > 3);
                        yield return new WaitForSecondsRealtime(0.03f);
                        break;
                    // "stick 0.7 0.7" walks up and to the right until "stick 0 0"
                    case "stick":
                        string[] push = words[1].Split(' ');
                        TazUOHost.PushStick(float.Parse(push[0]), float.Parse(push[1]));
                        break;
                    // "pad 0.7 0.7" does the same with a controller's left stick, "pad 0.7 0.7 gone" disconnects it while pushed
                    case "pad":
                        string[] pad = words[1].Split(' ');
                        TazUOHost.PushController(float.Parse(pad[0]), float.Parse(pad[1]), pad.Length < 3);
                        break;
                    // "hold LT + Y" holds the controller's buttons until "hold" without any
                    case "hold":
                        TazUOHost.HoldController(words.Length > 1 ? words[1] : "");
                        yield return new WaitForSecondsRealtime(0.15f);
                        break;
                    case "focus":
                        TazUOHost.FocusChanged(words[1] == "on");
                        break;
                    case "position":
                        Debug.Log($"[TazUO test] position {TazUOHost.Position}");
                        break;
                    case "type":
                        TazUOHost.Type(words[1].Replace('<', '\b')); // "type <<ab" deletes two characters first
                        yield return new WaitForSecondsRealtime(0.2f);
                        break;
                    // Types into the chat line and sends it
                    case "say":
                        TazUOHost.Type(words[1], true);
                        yield return new WaitForSecondsRealtime(0.5f);
                        break;
                    // "myra 50" opens the Myra test window with its list scrolled 50 pixels; "myra close" closes it
                    case "myra":
                        if (words[1] == "close")
                            TazUOHost.CloseMyraTestWindow();
                        else
                            TazUOHost.ShowMyraTestWindow(int.Parse(words[1]));

                        yield return new WaitForSecondsRealtime(0.5f);
                        break;
                    // "touch slider 60 0" puts a finger on a part of the Myra test window and drags it by 60, 0.
                    // "touch check 0 0 0 0.7" lands that far from the middle instead, in halves of the part's size.
                    // "touch" by itself only writes what the window holds.
                    case "touch":
                        if (words.Length == 1)
                        {
                            Debug.Log($"[TazUO test] {TazUOHost.DescribeMyraTestWindow()}");
                            break;
                        }

                        string[] touch = words[1].Split(' ');
                        Rect target = TazUOHost.FindInMyraTestWindow(touch[0]);
                        float Number(int i) => touch.Length > i ? float.Parse(touch[i], System.Globalization.CultureInfo.InvariantCulture) : 0;
                        Vector2 start = target.center + new Vector2(Number(3) * target.width, Number(4) * target.height) / 2, drag = new Vector2(Number(1), Number(2));
                        const int Steps = 12;

                        for (int n = 0; n <= Steps; n++)
                        {
                            Vector2 at = start + drag * n / Steps;
                            TazUOHost.Finger(1, (int)at.x, (int)at.y, n == Steps);
                            yield return null;
                        }

                        yield return new WaitForSecondsRealtime(0.3f);
                        Debug.Log($"[TazUO test] {step.Trim()}: {TazUOHost.DescribeMyraTestWindow()}");
                        break;
                    // "options tour" checks and pictures every page of the Options window, "options change" also changes
                    // every value on the way. "options list" writes all settings, "options profile" all saved values.
                    // "assistant" does the same for the Assistant, which has no list. "window tour" does it for each smaller
                    // window, "window open goto" opens one of them, and "window text" writes what the open ones say.
                    case "options":
                    case "assistant":
                    case "window":
                        if (words[1] is "tour" or "change")
                        {
                            Debug.Log($"[TazUO test] {words[0]} {TazUOHost.Tour(words[0], "open")}");
                            yield return new WaitForSecondsRealtime(0.5f);

                            for (int page = 1; TazUOHost.Tour(words[0], "next") is { } title; page++)
                            {
                                yield return new WaitForSecondsRealtime(0.15f);

                                if (words[1] == "tour")
                                    SaveShot($"{words[0]}{page:00}.png");

                                Debug.Log($"[TazUO test] page {page} {title}: {TazUOHost.Tour(words[0], words[1] == "tour" ? "check" : "change")}");
                                yield return null;
                            }
                        }
                        else if (words[1] is "list" or "profile")
                        {
                            File.WriteAllText(Path.Combine(Application.persistentDataPath, $"{words[0]}-{words[1]}.txt"), TazUOHost.Tour(words[0], words[1]));
                        }
                        else
                        {
                            Debug.Log($"[TazUO test] {words[0]} {TazUOHost.Tour(words[0], words[1])}");
                        }

                        yield return new WaitForSecondsRealtime(0.3f);
                        break;
                    // "press Add Entry" taps what has that text in a window or menu, a text box also by its hint. "press Edit#2"
                    // taps the second one.
                    case "press":
                        Rect button;

                        try
                        {
                            button = TazUOHost.FindText(words[1]);
                        }
                        catch (ArgumentException e)
                        {
                            Debug.Log($"[TazUO test] {e.Message}");
                            break;
                        }

                        yield return null; // it may have scrolled
                        TazUOHost.Finger(1, (int)button.center.x, (int)button.center.y, false);
                        yield return new WaitForSecondsRealtime(0.15f);
                        TazUOHost.Finger(1, (int)button.center.x, (int)button.center.y, true);
                        yield return new WaitForSecondsRealtime(0.35f);
                        break;
                    // "script play name.py" runs one of the player's scripts, "script stop name.py" stops it. "script status" writes
                    // which are running, "script wait 5" waits until none is, but no longer than that.
                    case "script":
                        float started = Time.realtimeSinceStartup;

                        if (words[1].StartsWith("wait "))
                        {
                            float limit = float.Parse(words[1].Substring(5));

                            while (TazUOHost.Script("status").Contains(" running") && Time.realtimeSinceStartup - started < limit)
                                yield return null;

                            Debug.Log($"[TazUO test] waited {(Time.realtimeSinceStartup - started) * 1000:0} ms: {TazUOHost.Script("status")}");
                            break;
                        }

                        Debug.Log($"[TazUO test] script {words[1]}: {TazUOHost.Script(words[1])}");
                        break;
                    case "error":
                        Debug.LogError(words[1]);
                        break;
                    // Goes to the background and back
                    case "leave":
                        TazUOHost.FocusChanged(false);
                        yield return new WaitForSecondsRealtime(0.3f);
                        TazUOHost.FocusChanged(true);
                        break;
                    // "measure 5" writes the frame rate over the next 5 seconds
                    case "measure":
                        float until = Time.realtimeSinceStartup + float.Parse(words[1]), from = Time.realtimeSinceStartup;
                        int frames = 0, slow = 0;
                        float longest = 0;
                        double busy = _busy;

                        while (Time.realtimeSinceStartup < until)
                        {
                            yield return null;
                            frames++;
                            longest = Mathf.Max(longest, Time.unscaledDeltaTime);
                            slow += Time.unscaledDeltaTime > 0.034f ? 1 : 0;
                        }

                        Debug.Log($"[TazUO test] {frames / (Time.realtimeSinceStartup - from):0.0} frames a second, TazUO busy {(_busy - busy) / frames * 1000:0.0} ms a frame, longest frame {longest * 1000:0} ms, {slow} over 34 ms{MemoryUse.Describe()}");
                        break;
                    case "sounds":
                        string sources = "";

                        foreach (AudioSource source in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
                            sources += $" [{source.isPlaying} volume {source.volume:0.00}]";

                        Debug.Log($"[TazUO test] sounds: {TazUOHost.DescribeSounds()}; sources{sources}");

                        // How loud it really is over two seconds, as heard
                        var heard = new float[1024];
                        string loudness = "";

                        for (int part = 0; part < 20; part++)
                        {
                            float peak = 0;

                            for (float end = Time.realtimeSinceStartup + 0.1f; Time.realtimeSinceStartup < end;)
                            {
                                AudioListener.GetOutputData(heard, 0);

                                foreach (float sample in heard)
                                    peak = Mathf.Max(peak, Mathf.Abs(sample));

                                yield return null;
                            }

                            loudness += $" {peak:0.000}";
                        }

                        Debug.Log($"[TazUO test] loudness:{loudness}");
                        break;
                    case "shot":
                        SaveShot(words[1]);
                        Debug.Log($"[TazUO test] {TazUOHost.Status}, {Screen.width}x{Screen.height}, {SystemInfo.graphicsDeviceType}{MemoryUse.Describe()}, saved {words[1]}");
                        break;
                }
            }

            Debug.Log("[TazUO test] script done");

#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(_running ? 0 : 1);
#endif
        }

        private double _busy; // seconds spent in TazUO so far

        private void Update()
        {
            if (!_running)
                return;

            try
            {
                if (Application.targetFrameRate != TazUOHost.FrameRate)
                    Application.targetFrameRate = TazUOHost.FrameRate;

                double began = Time.realtimeSinceStartupAsDouble;
                _running = TazUOHost.Tick(Time.unscaledDeltaTime);
                _busy += Time.realtimeSinceStartupAsDouble - began;

                if (!_running)
                    _message = "TazUO has closed.";
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }

        private void OnPostRender()
        {
            if (_running)
                TazUOHost.Present();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (_running)
                TazUOHost.FocusChanged(focused);
        }

        private void OnDestroy() => TazUOHost.Stop();

        private void Fail(Exception e)
        {
            Debug.LogException(e);
            _running = false;
            _message = "TazUO stopped: " + e.Message;
        }

        private static void SaveShot(string path)
        {
            path = Path.Combine(Application.persistentDataPath, path);
            var target = new RenderTexture(Screen.width, Screen.height, 0);
            var picture = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            TazUOHost.Present(target);
            RenderTexture.active = target;
            picture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            RenderTexture.active = null;
            File.WriteAllBytes(path, picture.EncodeToPNG());
            Destroy(picture);
            Destroy(target);
        }

        private static string FindUoFolder() =>
            Directory.GetDirectories(Application.persistentDataPath).FirstOrDefault(d =>
                Directory.GetFiles(d).Any(f => string.Equals(Path.GetFileName(f), "tiledata.mul", StringComparison.OrdinalIgnoreCase)))
            ?? throw new DirectoryNotFoundException("No folder with tiledata.mul in " + Application.persistentDataPath);

        private static string Argument(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : Environment.GetEnvironmentVariable(name.TrimStart('-'));
        }

        private Texture2D _disc;

        private void DrawJoystick()
        {
            if (Event.current.type != EventType.Repaint || !TazUOHost.TryGetJoystick(out Vector2 centre, out float radius, out Vector2 knob))
                return;

            if (_disc == null)
            {
                const int Size = 128;
                _disc = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };

                for (int y = 0; y < Size; y++)
                    for (int x = 0; x < Size; x++)
                        _disc.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(Size / 2f - new Vector2(x + 0.5f - Size / 2f, y + 0.5f - Size / 2f).magnitude)));

                _disc.Apply();
            }

            float opacity = (UserPreferences.JoystickOpacity.CurrentValue + 1) / 3f; // 1 for Normal
            GUI.color = new Color(1, 1, 1, 0.2f * opacity);
            GUI.DrawTexture(new Rect(centre - Vector2.one * radius, Vector2.one * radius * 2), _disc);
            GUI.color = new Color(1, 1, 1, 0.45f * opacity);
            GUI.DrawTexture(new Rect(knob - Vector2.one * radius * 0.45f, Vector2.one * radius * 0.9f), _disc);
            GUI.color = Color.white;
        }

        private void OnGUI()
        {
            DrawJoystick();

            if (_message == null)
                return;

            GUI.matrix = Matrix4x4.Scale(Vector3.one * Mathf.Max(1f, Screen.height / 600f));
            GUILayout.Label(_message);
        }
    }
}
