// MobileUO: Myra changes the mouse pointer's shape through SDL2. Touch screens have no pointer.

using System;

namespace SDL2
{
    public static class SDL
    {
        public enum SDL_SystemCursor
        {
            SDL_SYSTEM_CURSOR_ARROW,
            SDL_SYSTEM_CURSOR_IBEAM,
            SDL_SYSTEM_CURSOR_WAIT,
            SDL_SYSTEM_CURSOR_CROSSHAIR,
            SDL_SYSTEM_CURSOR_WAITARROW,
            SDL_SYSTEM_CURSOR_SIZENWSE,
            SDL_SYSTEM_CURSOR_SIZENESW,
            SDL_SYSTEM_CURSOR_SIZEWE,
            SDL_SYSTEM_CURSOR_SIZENS,
            SDL_SYSTEM_CURSOR_SIZEALL,
            SDL_SYSTEM_CURSOR_NO,
            SDL_SYSTEM_CURSOR_HAND
        }

        public static IntPtr SDL_CreateSystemCursor(SDL_SystemCursor id) => IntPtr.Zero;
        public static void SDL_SetCursor(IntPtr cursor) { }
    }
}
