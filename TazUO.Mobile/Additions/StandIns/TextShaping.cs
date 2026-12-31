// MobileUO: types from FontStashSharp.Base 1.2.2. The old game needs version 1.1.8 in Unity, which lacks them.
// They serve complex scripts such as Arabic, which TazUO doesn't turn on.

namespace FontStashSharp
{
    public struct ShapedGlyph
    {
        public int GlyphId, Cluster, FontSourceId, XAdvance, YAdvance, XOffset, YOffset;
    }

    public sealed class ShapedText
    {
        public ShapedGlyph[] Glyphs { get; set; }
        public string OriginalText { get; set; }
        public float FontSize { get; set; }
    }
}

namespace FontStashSharp.Interfaces
{
    public interface ITextShapingInfoProvider
    {
        int? GetFontSourceId(int codepoint);
        int GetTextShaperFontId(int fontSourceId);
        float CalculateScale(int fontSourceId, float fontSize);
    }

    public interface ITextShaper
    {
        int RegisterTtfFont(byte[] data);
        void RemoveFont(int id);
        ShapedText Shape(string text, float fontSize, ITextShapingInfoProvider provider);
    }
}

namespace FontStashSharp
{
    internal static class TextShapingMethods
    {
        public static float CalculateScaleForTextShaper(this Interfaces.IFontSource source, float fontSize) =>
            throw new System.NotSupportedException("Text shaping isn't set up.");
    }
}
