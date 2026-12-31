// MobileUO: C# builds $"..." strings through this type from .NET 6. With it, text spans can go straight
// into a string, which TazUO does and the older route can't.

using System.Buffers;
using System.Globalization;

namespace System.Runtime.CompilerServices
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
    internal sealed class InterpolatedStringHandlerAttribute : Attribute { }

    [InterpolatedStringHandler]
    internal ref struct DefaultInterpolatedStringHandler
    {
        private readonly IFormatProvider _provider;
        private char[] _buffer;
        private int _length;

        public DefaultInterpolatedStringHandler(int literalLength, int formattedCount) : this(literalLength, formattedCount, null) { }

        public DefaultInterpolatedStringHandler(int literalLength, int formattedCount, IFormatProvider provider)
        {
            _provider = provider;
            _buffer = ArrayPool<char>.Shared.Rent(Math.Max(256, literalLength + formattedCount * 11));
            _length = 0;
        }

        public void AppendLiteral(string value) => Append(value.AsSpan());

        public void AppendFormatted(string value) => Append(value.AsSpan());

        public void AppendFormatted(ReadOnlySpan<char> value) => Append(value);

        public void AppendFormatted(ReadOnlySpan<char> value, int alignment, string format = null) => Append(value, alignment);

        public void AppendFormatted(string value, int alignment, string format = null) => Append(value.AsSpan(), alignment);

        public void AppendFormatted(object value, int alignment = 0, string format = null) => Append(Text(value, format).AsSpan(), alignment);

        public void AppendFormatted<T>(T value) => Append(Text(value, null).AsSpan());

        public void AppendFormatted<T>(T value, string format) => Append(Text(value, format).AsSpan());

        public void AppendFormatted<T>(T value, int alignment) => Append(Text(value, null).AsSpan(), alignment);

        public void AppendFormatted<T>(T value, int alignment, string format) => Append(Text(value, format).AsSpan(), alignment);

        private string Text<T>(T value, string format)
        {
            if (_provider != null && _provider.GetFormat(typeof(ICustomFormatter)) is ICustomFormatter custom)
                return custom.Format(format, value, _provider);

            return value is IFormattable formattable ? formattable.ToString(format, _provider) : value?.ToString();
        }

        private void Append(ReadOnlySpan<char> value)
        {
            Reserve(value.Length);
            value.CopyTo(_buffer.AsSpan(_length));
            _length += value.Length;
        }

        private void Append(ReadOnlySpan<char> value, int alignment)
        {
            int padding = Math.Abs(alignment) - value.Length;

            if (padding <= 0)
            {
                Append(value);
                return;
            }

            Reserve(value.Length + padding);

            if (alignment > 0)
            {
                _buffer.AsSpan(_length, padding).Fill(' ');
                value.CopyTo(_buffer.AsSpan(_length + padding));
            }
            else
            {
                value.CopyTo(_buffer.AsSpan(_length));
                _buffer.AsSpan(_length + value.Length, padding).Fill(' ');
            }

            _length += value.Length + padding;
        }

        private void Reserve(int count)
        {
            if (_buffer.Length - _length >= count)
                return;

            char[] larger = ArrayPool<char>.Shared.Rent(Math.Max(_buffer.Length * 2, _length + count));
            _buffer.AsSpan(0, _length).CopyTo(larger);
            ArrayPool<char>.Shared.Return(_buffer);
            _buffer = larger;
        }

        public override string ToString() => new string(_buffer, 0, _length);

        public string ToStringAndClear()
        {
            string result = ToString();
            char[] buffer = _buffer;
            _buffer = Array.Empty<char>();
            _length = 0;

            if (buffer.Length > 0)
                ArrayPool<char>.Shared.Return(buffer);

            return result;
        }
    }
}
