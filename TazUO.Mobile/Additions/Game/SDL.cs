// MobileUO: SDL3 calls TazUO makes that the older client didn't. The rest live in
// Assets/Scripts/XNAEmulator/Input/SDL.cs, which both clients share.

using System;
using System.Runtime.InteropServices;

namespace SDL3
{
    public static unsafe partial class SDL
    {
        [Flags]
        public enum SDL_MessageBoxFlags : uint
        {
            SDL_MESSAGEBOX_ERROR = 0x10,
            SDL_MESSAGEBOX_WARNING = 0x20,
            SDL_MESSAGEBOX_INFORMATION = 0x40
        }

        [Flags]
        public enum SDL_MessageBoxButtonFlags : uint
        {
            SDL_MESSAGEBOX_BUTTON_RETURNKEY_DEFAULT = 1,
            SDL_MESSAGEBOX_BUTTON_ESCAPEKEY_DEFAULT = 2
        }

        public struct SDL_MessageBoxButtonData
        {
            public SDL_MessageBoxButtonFlags flags;
            public int buttonID;
            public byte* text;
        }

        public struct SDL_MessageBoxData
        {
            public SDL_MessageBoxFlags flags;
            public IntPtr window;
            public byte* title;
            public byte* message;
            public int numbuttons;
            public SDL_MessageBoxButtonData* buttons;
            public void* colorScheme;
        }

        /// <summary>The host shows these; until it's set they go to Unity's log.</summary>
        public static Action<string, string> MessageBoxShown;

        public static void SDL_ShowSimpleMessageBox(SDL_MessageBoxFlags flags, string title, string message, IntPtr window)
        {
            UnityEngine.Debug.LogError($"{title}: {message}");
            MessageBoxShown?.Invoke(title, message);
        }

        /// <summary>
        /// Waiting for an answer would freeze a phone, so this says no box was shown. The one caller, for a
        /// settings file that changed on disk, then keeps the file's version.
        /// </summary>
        public static bool SDL_ShowMessageBox(ref SDL_MessageBoxData data, out int button)
        {
            UnityEngine.Debug.LogWarning(Marshal.PtrToStringUTF8((IntPtr)data.message));
            button = -1;
            return false;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate bool SDL_EventFilter(IntPtr userdata, SDL_Event* sdlEvent);

        private static SDL_EventFilter _filter;

        public static void SDL_SetEventFilter(SDL_EventFilter filter, IntPtr userdata) => _filter = filter;

        /// <summary>Unity's input goes to TazUO through here, as if SDL had sent it.</summary>
        internal static void Send(ref SDL_Event sdlEvent)
        {
            fixed (SDL_Event* p = &sdlEvent)
                _filter?.Invoke(IntPtr.Zero, p);
        }

        public static SDLBool SDL_PushEvent(ref SDL_Event sdlEvent)
        {
            Send(ref sdlEvent);
            return true;
        }

        /// <summary>Where the pointer was last, in pixels from the top left. Set by the input bridge.</summary>
        internal static float PointerX, PointerY;

        public static SDL_MouseButtonFlags SDL_GetMouseState(out float x, out float y)
        {
            x = PointerX;
            y = PointerY;
            return 0;
        }

        // The window always starts at 0, 0, so both functions agree
        public static SDL_MouseButtonFlags SDL_GetGlobalMouseState(out float x, out float y) => SDL_GetMouseState(out x, out y);

        public static bool SDL_HideCursor()
        {
            UnityEngine.Cursor.visible = false;
            return true;
        }

        public static bool SDL_ShowCursor()
        {
            UnityEngine.Cursor.visible = true;
            return true;
        }

        /// <summary>
        /// Describes pixels the caller owns. TazUO reads cursor hotspots through this; it makes 32 at
        /// startup and never frees them, on desktop either.
        /// </summary>
        public static IntPtr SDL_CreateSurfaceFrom(int width, int height, SDL_PixelFormat format, IntPtr pixels, int pitch)
        {
            var surface = (SDL_Surface*)Marshal.AllocHGlobal(sizeof(SDL_Surface));
            *surface = new SDL_Surface { w = width, h = height, pitch = pitch, pixels = pixels, refcount = 1 };
            return (IntPtr)surface;
        }

        // Microphone input for voice recognition, which is stubbed out
        public enum SDL_AudioFormat
        {
            SDL_AUDIO_S16LE = 0x8010
        }

        public struct SDL_AudioSpec
        {
            public SDL_AudioFormat format;
            public int channels;
            public int freq;
        }

        public delegate void SDL_AudioStreamCallback(IntPtr userdata, IntPtr stream, int additional, int total);

        public static IntPtr SDL_OpenAudioDeviceStream(uint device, ref SDL_AudioSpec spec, SDL_AudioStreamCallback callback, IntPtr userdata) => IntPtr.Zero;
        public static bool SDL_ResumeAudioStreamDevice(IntPtr stream) => false;
        public static bool SDL_PauseAudioStreamDevice(IntPtr stream) => false;
        public static void SDL_DestroyAudioStream(IntPtr stream) { }
        public static int SDL_GetAudioStreamAvailable(IntPtr stream) => 0;
        public static int SDL_GetAudioStreamData(IntPtr stream, IntPtr buffer, int length) => 0;

        public const string SDL_HINT_RENDER_DRIVER = "SDL_RENDER_DRIVER";
    }
}
