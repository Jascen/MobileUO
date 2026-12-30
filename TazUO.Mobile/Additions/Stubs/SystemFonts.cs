// MobileUO: SixLabors.Fonts has no .NET Standard build, and phones don't expose system fonts as
// files. Reporting no system fonts leaves TazUO's embedded and user fonts working.

using System;
using System.Collections.Generic;

namespace SixLabors.Fonts
{
    internal readonly struct FontFamily
    {
        public string Name => null;

        public bool TryGetPaths(out IEnumerable<string> paths)
        {
            paths = Array.Empty<string>();
            return false;
        }
    }

    internal static class SystemFonts
    {
        public static IEnumerable<FontFamily> Families => Array.Empty<FontFamily>();

        public static bool TryGet(string name, out FontFamily family)
        {
            family = default;
            return false;
        }
    }
}
