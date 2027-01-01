// MobileUO: methods added to .NET after .NET Standard 2.1, supplied as C# 14 extension members so
// TazUO's calls compile unchanged. A real method always wins, so these fall away if Unity gains them.

using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace System
{
    internal static class NewerSystemMethods
    {
        extension(ArgumentNullException)
        {
            public static void ThrowIfNull(object argument, [CallerArgumentExpression(nameof(argument))] string paramName = null)
            {
                if (argument is null)
                    throw new ArgumentNullException(paramName);
            }
        }

        extension(ArgumentOutOfRangeException)
        {
            public static void ThrowIfNegative(int value, [CallerArgumentExpression(nameof(value))] string paramName = null)
            {
                if (value < 0)
                    throw new ArgumentOutOfRangeException(paramName, value, "Value must not be negative.");
            }

            public static void ThrowIfNegativeOrZero(int value, [CallerArgumentExpression(nameof(value))] string paramName = null)
            {
                if (value <= 0)
                    throw new ArgumentOutOfRangeException(paramName, value, "Value must be positive.");
            }
        }

        extension(ArgumentException)
        {
            public static void ThrowIfNullOrWhiteSpace(string argument, [CallerArgumentExpression(nameof(argument))] string paramName = null)
            {
                if (argument is null)
                    throw new ArgumentNullException(paramName);

                if (string.IsNullOrWhiteSpace(argument))
                    throw new ArgumentException("Value must not be empty.", paramName);
            }
        }

        extension(Enum)
        {
            public static T[] GetValues<T>() where T : struct, Enum => (T[])Enum.GetValues(typeof(T));
            public static string[] GetNames<T>() where T : struct, Enum => Enum.GetNames(typeof(T));
            public static string GetName<T>(T value) where T : struct, Enum => Enum.GetName(typeof(T), value);
            public static bool IsDefined<T>(T value) where T : struct, Enum => Enum.IsDefined(typeof(T), value);
        }

        extension(Array)
        {
            public static void Clear(Array array) => Array.Clear(array, 0, array.Length);
        }

        extension(char)
        {
            public static bool IsAsciiDigit(char c) => c >= '0' && c <= '9';
            public static bool IsAsciiLetter(char c) => (uint)((c | 0x20) - 'a') <= 'z' - 'a';
            public static bool IsAsciiHexDigit(char c) => IsAsciiDigit(c) || (uint)((c | 0x20) - 'a') <= 'f' - 'a';
        }

        extension(BitConverter)
        {
            public static float UInt32BitsToSingle(uint value) => BitConverter.Int32BitsToSingle((int)value);
        }

        extension(Convert)
        {
            public static string ToHexString(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", string.Empty);
        }

        extension(Encoding)
        {
            public static Encoding Latin1 => Encoding.GetEncoding(28591);
        }

        extension(Interlocked)
        {
            public static uint Increment(ref uint value) => (uint)Interlocked.Increment(ref Unsafe.As<uint, int>(ref value));
        }

        extension(Stopwatch)
        {
            public static TimeSpan GetElapsedTime(long start) =>
                new TimeSpan((long)((Stopwatch.GetTimestamp() - start) * ((double)TimeSpan.TicksPerSecond / Stopwatch.Frequency)));
        }

        extension(SHA256)
        {
            public static byte[] HashData(byte[] data)
            {
                using SHA256 hash = SHA256.Create();
                return hash.ComputeHash(data);
            }

            public static byte[] HashData(Stream data)
            {
                using SHA256 hash = SHA256.Create();
                return hash.ComputeHash(data);
            }
        }

        extension(Group group)
        {
            public ReadOnlySpan<char> ValueSpan => group.Value.AsSpan();
        }

        extension<T>(ReadOnlyCollection<T>)
        {
            public static ReadOnlyCollection<T> Empty => EmptyCollection<T>.Value;
        }

        private static class EmptyCollection<T>
        {
            public static readonly ReadOnlyCollection<T> Value = new ReadOnlyCollection<T>(Array.Empty<T>());
        }

        extension(string)
        {
            public static string Concat(ReadOnlySpan<char> first, ReadOnlySpan<char> second)
            {
                var result = new string('\0', first.Length + second.Length);

                unsafe
                {
                    // The string was just created here, so nothing else can observe it changing.
                    fixed (char* p = result)
                    {
                        first.CopyTo(new Span<char>(p, first.Length));
                        second.CopyTo(new Span<char>(p + first.Length, second.Length));
                    }
                }

                return result;
            }

            public static string Concat(ReadOnlySpan<char> first, ReadOnlySpan<char> second, ReadOnlySpan<char> third) =>
                new StringBuilder(first.Length + second.Length + third.Length).Append(first).Append(second).Append(third).ToString();
        }

        public static string ReplaceLineEndings(this string text, string replacement)
        {
            var result = new StringBuilder(text.Length);

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];

                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    i++;

                if (c == '\r' || c == '\n' || c == '\f' || c == '\u0085' || c == '\u2028' || c == '\u2029')
                    result.Append(replacement);
                else
                    result.Append(c);
            }

            return result.ToString();
        }

        public static string ReplaceLineEndings(this string text) => text.ReplaceLineEndings(Environment.NewLine);

        public static bool Contains<T>(this ReadOnlySpan<T> span, T value, IEqualityComparer<T> comparer = null) =>
            span.IndexOf(value, comparer) >= 0;

        public static int IndexOf<T>(this ReadOnlySpan<T> span, T value, IEqualityComparer<T> comparer = null)
        {
            comparer ??= EqualityComparer<T>.Default;

            for (int i = 0; i < span.Length; i++)
            {
                if (comparer.Equals(span[i], value))
                    return i;
            }

            return -1;
        }

        public static void Sort<T>(this Span<T> span)
        {
            T[] sorted = span.ToArray();
            Array.Sort(sorted);
            sorted.AsSpan().CopyTo(span);
        }

        public static unsafe void* ToPointer(this nint value) => (void*)value;

        public static int IndexOfAnyInRange(this ReadOnlySpan<char> span, char low, char high)
        {
            for (int i = 0; i < span.Length; i++)
            {
                if (span[i] >= low && span[i] <= high)
                    return i;
            }

            return -1;
        }

        public static void ReadExactly(this Stream stream, byte[] buffer, int offset, int count)
        {
            while (count > 0)
            {
                int read = stream.Read(buffer, offset, count);

                if (read <= 0)
                    throw new EndOfStreamException();

                offset += read;
                count -= read;
            }
        }
    }
}

namespace System
{
    // Separate from the class above: two HashData(byte[]) methods can't share one
    internal static class NewerSha1Methods
    {
        extension(SHA1)
        {
            public static byte[] HashData(byte[] data)
            {
                using SHA1 hash = SHA1.Create();
                return hash.ComputeHash(data);
            }

            public static byte[] HashData(Stream data)
            {
                using SHA1 hash = SHA1.Create();
                return hash.ComputeHash(data);
            }
        }
    }
}

namespace System.IO
{
    internal static class NewerIoMethods
    {
        extension(File)
        {
            /// <summary>Replaces an existing file in one step, so a reader never sees it missing.</summary>
            public static void Move(string sourceFileName, string destFileName, bool overwrite)
            {
                if (!overwrite || !File.Exists(destFileName))
                {
                    File.Move(sourceFileName, destFileName);
                    return;
                }

                try
                {
                    File.Replace(sourceFileName, destFileName, null);
                }
                catch (IOException) when (File.Exists(sourceFileName))
                {
                    // Replace can't go from one storage to another, and on Android the temporary folder is on a different one
                    // than the player's files. So the copying is done beside the old file, which stays whole until the end.
                    string beside = destFileName + ".new";

                    try
                    {
                        File.Copy(sourceFileName, beside, true);
                        File.Replace(beside, destFileName, null);
                    }
                    catch
                    {
                        File.Delete(beside);
                        throw;
                    }

                    File.Delete(sourceFileName);
                }
            }
        }

        extension(Path)
        {
            public static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

            public static string TrimEndingDirectorySeparator(string path)
            {
                if (string.IsNullOrEmpty(path) || path.Length <= (Path.GetPathRoot(path)?.Length ?? 0))
                    return path;

                char last = path[path.Length - 1];

                return last == Path.DirectorySeparatorChar || last == Path.AltDirectorySeparatorChar
                    ? path.Substring(0, path.Length - 1)
                    : path;
            }
        }
    }
}

namespace System.Net.Http
{
    internal static class NewerHttpMethods
    {
        extension(HttpRequestException exception)
        {
            /// <summary>Unity's version doesn't record it.</summary>
            public HttpStatusCode? StatusCode => null;
        }
    }
}

namespace SixLabors.ImageSharp.Formats.Png
{
    internal static class NewerImageMethods
    {
        extension(PngEncoder encoder)
        {
            /// <summary>Renamed in ImageSharp 3; Unity has version 2.</summary>
            public bool SkipMetadata
            {
                get => encoder.IgnoreMetadata;
                set => encoder.IgnoreMetadata = value;
            }
        }
    }
}
