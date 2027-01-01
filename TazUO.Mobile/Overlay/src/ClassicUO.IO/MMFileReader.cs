using System;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.CompilerServices;
using System.Threading;

namespace ClassicUO.IO
{
    public class MMFileReader : FileReader
    {
        private readonly MemoryMappedViewAccessor _accessor;
        private readonly MemoryMappedFile _mmf;
        private readonly BinaryReader _file;
        private unsafe byte* _ptr;

        // MobileUO: TazUO leaves its files open until its process ends. Here the player can quit and start again in the same one.
        // The files take 2.6 GB of addresses, and iOS didn't have enough for a second set.
        private static readonly HashSet<MMFileReader> _open = new HashSet<MMFileReader>();
        private int _users = 1; // this object, and each read going on in the background, which would crash if the file went away
        private int _closed, _unmapped;

        /// <summary>Closes every file still open. One that is being read goes away once that read is done.</summary>
        public static void CloseAll()
        {
            MMFileReader[] files;

            lock (_open)
            {
                files = new MMFileReader[_open.Count];
                _open.CopyTo(files);
            }

            foreach (MMFileReader file in files)
                file.Dispose();
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void Enter()
        {
            Interlocked.Increment(ref _users);

            if (Volatile.Read(ref _closed) == 0)
                return;

            Leave();
            throw new ObjectDisposedException(nameof(MMFileReader));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void Leave()
        {
            if (Interlocked.Decrement(ref _users) == 0)
                Unmap();
        }

        private void Unmap()
        {
            if (Interlocked.Exchange(ref _unmapped, 1) != 0)
                return;

            _accessor?.SafeMemoryMappedViewHandle.ReleasePointer();
            _accessor?.Dispose();
            _mmf?.Dispose();
        }

        public MMFileReader(FileStream stream) : base(stream)
        {
            if (Length <= 0)
                return;

            _mmf = MemoryMappedFile.CreateFromFile
            (
                stream,
                null,
                0,
                MemoryMappedFileAccess.Read,
                HandleInheritability.None,
                false
            );

            _accessor = _mmf.CreateViewAccessor(0, Length, MemoryMappedFileAccess.Read);

            try
            {
                unsafe
                {
                    _accessor.SafeMemoryMappedViewHandle.AcquirePointer(ref _ptr);
                    _file = new BinaryReader(new UnmanagedMemoryStream(_ptr, Length));
                }
            }
            catch (Exception ex)
            {
                _accessor.SafeMemoryMappedViewHandle.ReleasePointer();

                throw new InvalidOperationException("Failed to acquire memory-mapped file pointer.", ex);
            }

            lock (_open) // MobileUO
                _open.Add(this);
        }

        public override BinaryReader Reader => _file;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override unsafe T ReadAt<T>(long offset)
        {
            Enter(); // MobileUO
            T value = Unsafe.ReadUnaligned<T>(_ptr + offset);
            Leave();
            return value;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override unsafe void ReadAt(long offset, Span<byte> buffer)
        {
            Enter(); // MobileUO
            new ReadOnlySpan<byte>(_ptr + offset, buffer.Length).CopyTo(buffer);
            Leave();
        }

        public override void Dispose()
        {
            // MobileUO: once only, and the memory when nobody reads it any more
            if (Interlocked.Exchange(ref _closed, 1) != 0)
                return;

            lock (_open)
                _open.Remove(this);

            base.Dispose();
            Leave();
        }
    }
}
