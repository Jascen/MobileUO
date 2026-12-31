// MobileUO: stand-in for .NET 6's ZLibStream: a two-byte header, a deflate stream, and an Adler-32
// checksum. The checksum is written when compressing and not verified when decompressing.

namespace System.IO.Compression
{
    public sealed class ZLibStream : Stream
    {
        private readonly Stream _stream;
        private readonly DeflateStream _deflate;
        private readonly bool _compressing;
        private readonly bool _leaveOpen;
        private bool _headerRead;
        private bool _disposed;
        private uint _a = 1, _b;

        public ZLibStream(Stream stream, CompressionMode mode) : this(stream, mode, false) { }

        public ZLibStream(Stream stream, CompressionMode mode, bool leaveOpen)
        {
            _stream = stream ?? throw new ArgumentNullException(nameof(stream));
            _compressing = mode == CompressionMode.Compress;
            _leaveOpen = leaveOpen;

            if (_compressing)
            {
                _stream.WriteByte(0x78);
                _stream.WriteByte(0x9C);
            }

            _deflate = new DeflateStream(stream, mode, true);
        }

        public override bool CanRead => !_compressing;
        public override bool CanSeek => false;
        public override bool CanWrite => _compressing;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            ReadHeader();
            return _deflate.Read(buffer, offset, count);
        }

        public override int Read(Span<byte> buffer)
        {
            ReadHeader();
            return _deflate.Read(buffer);
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            for (int i = offset; i < offset + count; i++)
            {
                _a = (_a + buffer[i]) % 65521;
                _b = (_b + _a) % 65521;
            }

            _deflate.Write(buffer, offset, count);
        }

        public override void Flush() => _deflate.Flush();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        private void ReadHeader()
        {
            if (_headerRead)
                return;

            _headerRead = true;
            int cmf = _stream.ReadByte();
            int flags = _stream.ReadByte();

            if (cmf < 0 || flags < 0 || (cmf & 0x0F) != 8 || ((cmf << 8) | flags) % 31 != 0 || (flags & 0x20) != 0)
                throw new InvalidDataException("The archive entry was compressed using an unsupported compression method.");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_disposed)
            {
                _disposed = true;
                _deflate.Dispose();

                if (_compressing)
                {
                    uint adler = (_b << 16) | _a;
                    _stream.WriteByte((byte)(adler >> 24));
                    _stream.WriteByte((byte)(adler >> 16));
                    _stream.WriteByte((byte)(adler >> 8));
                    _stream.WriteByte((byte)adler);
                }

                if (!_leaveOpen)
                    _stream.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
