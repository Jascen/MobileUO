// MobileUO: the attribute from .NET 7. Generators/RegexGenerator.cs supplies the method bodies.

namespace System.Text.RegularExpressions
{
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class GeneratedRegexAttribute : Attribute
    {
        public GeneratedRegexAttribute(string pattern) { }
        public GeneratedRegexAttribute(string pattern, RegexOptions options) { }
    }
}
