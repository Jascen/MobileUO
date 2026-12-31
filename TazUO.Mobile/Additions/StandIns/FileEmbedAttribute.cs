// MobileUO: marks methods that Generators/FileEmbedGenerator.cs fills with a file's contents.

using System;

namespace FileEmbed
{
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class FileEmbedAttribute : Attribute
    {
        public FileEmbedAttribute(string path) { }
    }
}
