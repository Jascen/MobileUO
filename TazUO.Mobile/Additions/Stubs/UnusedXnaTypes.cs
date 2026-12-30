// MobileUO: XNA types that libraries mention but TazUO doesn't use on mobile.

using System;
using System.Collections.Generic;

namespace Microsoft.Xna.Framework.Graphics
{
    /// <summary>TazUO has its own ClassicUO.Renderer.SpriteFont.</summary>
    public sealed class SpriteFont
    {
        private SpriteFont() { }
    }
}

namespace Microsoft.Xna.Framework.Input.Touch
{
    public struct TouchLocation
    {
        public Vector2 Position { get; set; }
    }

    public sealed class TouchCollection : List<TouchLocation>
    {
        public bool IsConnected => false;
    }

    /// <summary>TazUO hands Myra a mouse position instead, so nothing arrives here.</summary>
    public static class TouchPanel
    {
        private static readonly TouchCollection None = new TouchCollection();
        public static TouchCollection GetState() => None;
    }
}

namespace Microsoft.Xna.Framework.Graphics
{
    public class NoSuitableGraphicsDeviceException : Exception
    {
        public NoSuitableGraphicsDeviceException(string message) : base(message) { }
    }
}

namespace Microsoft.Xna.Framework
{
    /// <summary>Unity logs its own graphics messages.</summary>
    public static class FNALoggerEXT
    {
        public static Action<string> LogInfo, LogWarn, LogError;
    }
}
