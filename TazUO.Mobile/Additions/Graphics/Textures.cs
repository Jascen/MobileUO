// MobileUO: XNA textures on Unity. Pixels are stored exactly as XNA gives them, top row first.

using System;
using System.IO;
using System.Runtime.InteropServices;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Microsoft.Xna.Framework.Graphics
{
    public abstract class Texture : GraphicsResource
    {
        protected Texture(GraphicsDevice device) : base(device) { }

        public UnityEngine.Texture UnityTexture { get; protected set; }
        public bool IsDisposed { get; private set; }
        public SurfaceFormat Format => SurfaceFormat.Color;
        public int LevelCount => 1;
        public string Name { get; set; }
        public object Tag { get; set; }

        protected virtual void Dispose(bool disposing) { }

        public override void Dispose()
        {
            if (IsDisposed)
                return;

            IsDisposed = true;
            Dispose(true);
            UnityEngine.Texture texture = UnityTexture;
            UnityTexture = null;

            if (texture != null)
            {
                UnityMainThreadDispatcher.Dispatch(() =>
                {
                    if (texture is RenderTexture target)
                        target.Release();

                    UnityEngine.Object.Destroy(texture);
                });
            }

            GC.SuppressFinalize(this);
        }
    }

    public enum CubeMapFace
    {
        PositiveX,
        NegativeX,
        PositiveY,
        NegativeY,
        PositiveZ,
        NegativeZ
    }

    /// <summary>Only named by the asset library; TazUO has no cube textures.</summary>
    public class TextureCube : Texture
    {
        public TextureCube(GraphicsDevice device, int size, bool mipMap, SurfaceFormat format) : base(device) =>
            throw new NotSupportedException("Cube textures aren't supported.");

        public void SetData<T>(CubeMapFace face, int level, Rectangle? rect, T[] data, int startIndex, int elementCount) where T : struct { }
    }

    public class Texture2D : Texture
    {
        protected Texture2D(GraphicsDevice device) : base(device) { }

        public Texture2D(GraphicsDevice device, int width, int height) : this(device, width, height, false, SurfaceFormat.Color) { }

        public Texture2D(GraphicsDevice device, int width, int height, bool mipMap, SurfaceFormat format) : base(device)
        {
            if (width <= 0 || height <= 0)
                throw new ArgumentOutOfRangeException(width <= 0 ? nameof(width) : nameof(height));

            if (format != SurfaceFormat.Color)
                throw new NotSupportedException($"Texture format {format} isn't supported.");

            Width = width;
            Height = height;
            UnityMainThreadDispatcher.Dispatch(Create);
        }

        public int Width { get; protected set; }
        public int Height { get; protected set; }
        public Rectangle Bounds => new Rectangle(0, 0, Width, Height);

        private bool _staged;

        private void Create()
        {
            var texture = new UnityEngine.Texture2D(Width, Height, TextureFormat.RGBA32, false, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            // Unity leaves new textures white or random; XNA's start transparent
            NativeArray<byte> pixels = texture.GetRawTextureData<byte>();
            pixels.AsSpan().Clear();
            UnityTexture = texture;

            if (_staged = TextureUploads.IsStaged(Width, Height))
                texture.Apply(false, true);
            else
                TextureUploads.MarkChanged(this);
        }

        public void SetData<T>(T[] data) where T : struct => SetData(0, null, data, 0, data.Length);

        public void SetData<T>(T[] data, int startIndex, int elementCount) where T : struct => SetData(0, null, data, startIndex, elementCount);

        public unsafe void SetData<T>(int level, Rectangle? rect, T[] data, int startIndex, int elementCount) where T : struct
        {
            Span<byte> bytes = MemoryMarshal.AsBytes(data.AsSpan(startIndex, elementCount));

            fixed (byte* p = bytes)
                SetDataPointerEXT(level, rect, (IntPtr)p, bytes.Length);
        }

        public unsafe void SetDataPointerEXT(int level, Rectangle? rect, IntPtr data, int dataLength)
        {
            if (data == IntPtr.Zero)
                throw new ArgumentNullException(nameof(data));

            if (level != 0)
                throw new NotSupportedException("Textures have no smaller versions (mipmaps).");

            Rectangle area = rect ?? Bounds;

            if (area.X < 0 || area.Y < 0 || area.Right > Width || area.Bottom > Height)
                throw new ArgumentException($"{area} is outside a {Width}x{Height} texture.");

            if (dataLength < area.Width * area.Height * 4)
                throw new ArgumentException($"{dataLength} bytes can't fill {area}.");

            if (UnityMainThreadDispatcher.IsMainThread())
            {
                Upload(area, new ReadOnlySpan<byte>((void*)data, dataLength));
                return;
            }

            // The caller's memory may be gone by the time the main thread gets here
            byte[] copy = new ReadOnlySpan<byte>((void*)data, dataLength).ToArray();
            UnityMainThreadDispatcher.Dispatch(() => Upload(area, copy));
        }

        private void Upload(Rectangle area, ReadOnlySpan<byte> source)
        {
            if (!(UnityTexture is UnityEngine.Texture2D texture))
                return;

            if (_staged)
            {
                TextureUploads.Stage(this, area, source);
                return;
            }

            Span<byte> pixels = texture.GetRawTextureData<byte>().AsSpan();
            int row = area.Width * 4;

            for (int y = 0; y < area.Height; y++)
                source.Slice(y * row, row).CopyTo(pixels.Slice(((area.Y + y) * Width + area.X) * 4, row));

            TextureUploads.MarkChanged(this);
        }

        public void GetData<T>(T[] data) where T : struct => GetData(0, null, data, 0, data.Length);

        public void GetData<T>(T[] data, int startIndex, int elementCount) where T : struct => GetData(0, null, data, startIndex, elementCount);

        public void GetData<T>(int level, Rectangle? rect, T[] data, int startIndex, int elementCount) where T : struct =>
            Read(UnityTexture, rect, data, startIndex, elementCount);

        internal static void Read<T>(UnityEngine.Texture texture, Rectangle? rect, T[] data, int startIndex, int elementCount) where T : struct
        {
            Span<byte> target = MemoryMarshal.AsBytes(data.AsSpan(startIndex, elementCount));
            Rectangle area = rect ?? new Rectangle(0, 0, texture.width, texture.height);
            int row = area.Width * 4;

            if (target.Length < row * area.Height)
                throw new ArgumentException($"The array is too small for {area}.");

            TextureUploads.Flush();
            ReadOnlySpan<byte> pixels;

            if (texture is UnityEngine.Texture2D readable && readable.isReadable)
            {
                pixels = readable.GetRawTextureData<byte>().AsReadOnlySpan();
            }
            else
            {
                AsyncGPUReadbackRequest request = AsyncGPUReadback.Request(texture, 0, TextureFormat.RGBA32);
                request.WaitForCompletion();

                if (request.hasError)
                    throw new InvalidOperationException("Couldn't read the image back from the graphics chip.");

                pixels = request.GetData<byte>().AsReadOnlySpan();
            }

            for (int y = 0; y < area.Height; y++)
                pixels.Slice(((area.Y + y) * texture.width + area.X) * 4, row).CopyTo(target.Slice(y * row, row));
        }

        public static Texture2D FromStream(GraphicsDevice device, Stream stream)
        {
            StbImageSharp.ImageResult image = StbImageSharp.ImageResult.FromStream(stream, StbImageSharp.ColorComponents.RedGreenBlueAlpha);
            var texture = new Texture2D(device, image.Width, image.Height);
            texture.SetData(image.Data);
            return texture;
        }

        public void SaveAsPng(Stream stream, int width, int height)
        {
            if (width != Width || height != Height)
                throw new NotSupportedException("Resizing while saving isn't supported.");

            // PNG encoding expects Unity's bottom-row-first order
            byte[] pixels = new byte[Width * Height * 4], flipped = new byte[pixels.Length];
            GetData(pixels);

            for (int y = 0; y < Height; y++)
                Buffer.BlockCopy(pixels, y * Width * 4, flipped, (Height - 1 - y) * Width * 4, Width * 4);

            byte[] png = ImageConversion.EncodeArrayToPNG(flipped, GraphicsFormat.R8G8B8A8_UNorm, (uint)Width, (uint)Height);
            stream.Write(png, 0, png.Length);
        }
    }

    public class RenderTarget2D : Texture2D
    {
        public RenderTarget2D(GraphicsDevice device, int width, int height)
            : this(device, width, height, false, SurfaceFormat.Color, DepthFormat.Depth24Stencil8) { }

        public RenderTarget2D(GraphicsDevice device, int width, int height, bool mipMap, SurfaceFormat format, DepthFormat depth,
            int multiSampleCount = 0, RenderTargetUsage usage = RenderTargetUsage.DiscardContents) : base(device)
        {
            Width = width;
            Height = height;
            RenderTargetUsage = usage;
            UnityTexture = Create(width, height);
        }

        public RenderTargetUsage RenderTargetUsage { get; }

        internal static RenderTexture Create(int width, int height)
        {
            var texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = false,
                antiAliasing = 1,
                hideFlags = HideFlags.HideAndDontSave
            };

            texture.Create();
            return texture;
        }
    }
}
