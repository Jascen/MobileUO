// MobileUO: XNA vertex and index buffers, drawn through pooled Unity meshes.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Rendering;
using UGraphics = UnityEngine.Graphics;

namespace Microsoft.Xna.Framework.Graphics
{
    public class IndexBuffer : GraphicsResource
    {
        internal ushort[] Data;

        public IndexBuffer(GraphicsDevice device, IndexElementSize size, int count, BufferUsage usage) : base(device)
        {
            if (size != IndexElementSize.SixteenBits)
                throw new NotSupportedException("Only 16-bit indices are supported.");

            Data = new ushort[count];
        }

        /// <summary>Goes up when the indices change, so meshes know to take the new ones.</summary>
        internal int Version { get; private set; }

        public void SetData<T>(T[] data) where T : struct => SetData(data, 0, data.Length);

        public void SetData<T>(T[] data, int startIndex, int elementCount) where T : struct
        {
            MemoryMarshal.Cast<T, ushort>(data.AsSpan(startIndex, elementCount)).CopyTo(Data);
            Version++;
        }

        public unsafe void SetDataPointerEXT(int offsetInBytes, IntPtr data, int dataLength, SetDataOptions options)
        {
            new ReadOnlySpan<ushort>((void*)data, dataLength / 2).CopyTo(Data.AsSpan(offsetInBytes / 2));
            Version++;
        }
    }

    public class DynamicIndexBuffer : IndexBuffer
    {
        public DynamicIndexBuffer(GraphicsDevice device, IndexElementSize size, int count, BufferUsage usage) : base(device, size, count, usage) { }
    }

    /// <summary>
    /// Each upload goes to its own mesh, because Unity may still be drawing the previous one.
    /// Meshes return to the pool a few frames later. Most uploads are small, so each size has its own pool.
    /// </summary>
    public class VertexBuffer : GraphicsResource
    {
        private const MeshUpdateFlags NoChecks = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices |
                                                 MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;
        private const int FramesInUse = 3, SmallestMesh = 64;

        private sealed class Chunk
        {
            public Mesh Mesh;
            public int Capacity, FirstVertex, Frame, IndexCount, IndexVersion = -1;
            public IndexBuffer Indices;
        }

        private readonly Dictionary<int, Queue<Chunk>> _used = new Dictionary<int, Queue<Chunk>>();
        private readonly VertexAttributeDescriptor[] _layout;
        private readonly int _stride;
        private readonly int _capacity;
        private NativeArray<byte> _upload;
        private Chunk _current;

        public VertexBuffer(GraphicsDevice device, VertexDeclaration declaration, int count, BufferUsage usage) : base(device)
        {
            _stride = declaration.VertexStride;
            _capacity = count;
            _layout = Layout(declaration.GetVertexElements());
        }

        public VertexBuffer(GraphicsDevice device, Type type, int count, BufferUsage usage)
            : this(device, VertexDeclaration.FromType(type), count, usage) { }

        public bool IsDisposed { get; private set; }

        private static VertexAttributeDescriptor[] Layout(VertexElement[] elements)
        {
            var layout = new VertexAttributeDescriptor[elements.Length];

            for (int i = 0; i < elements.Length; i++)
            {
                VertexElement e = elements[i];
                VertexAttribute attribute = e.VertexElementUsage switch
                {
                    VertexElementUsage.Position => VertexAttribute.Position,
                    VertexElementUsage.Normal => VertexAttribute.Normal,
                    VertexElementUsage.Color => VertexAttribute.Color,
                    VertexElementUsage.TextureCoordinate => VertexAttribute.TexCoord0 + e.UsageIndex,
                    _ => throw new NotSupportedException($"Vertex element {e.VertexElementUsage} isn't supported.")
                };

                layout[i] = e.VertexElementFormat switch
                {
                    VertexElementFormat.Vector2 => new VertexAttributeDescriptor(attribute, VertexAttributeFormat.Float32, 2),
                    VertexElementFormat.Vector3 => new VertexAttributeDescriptor(attribute, VertexAttributeFormat.Float32, 3),
                    VertexElementFormat.Vector4 => new VertexAttributeDescriptor(attribute, VertexAttributeFormat.Float32, 4),
                    VertexElementFormat.Color => new VertexAttributeDescriptor(attribute, VertexAttributeFormat.UNorm8, 4),
                    _ => throw new NotSupportedException($"Vertex format {e.VertexElementFormat} isn't supported.")
                };
            }

            return layout;
        }

        public unsafe void SetDataPointerEXT(int offsetInBytes, IntPtr data, int dataLength, SetDataOptions options)
        {
            // Unity's editor only accepts memory it allocated itself, so the data goes through this
            if (!_upload.IsCreated)
                _upload = new NativeArray<byte>(_capacity * _stride, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);

            UnsafeUtility.MemCpy(_upload.GetUnsafePtr(), (void*)data, dataLength);

            Chunk chunk = Take(dataLength / _stride);
            chunk.FirstVertex = offsetInBytes / _stride;
            chunk.Mesh.SetVertexBufferData(_upload, 0, 0, dataLength, 0, NoChecks);
            _current = chunk;
        }

        public unsafe void SetData<T>(T[] data, int startIndex, int elementCount) where T : struct
        {
            Span<byte> bytes = MemoryMarshal.AsBytes(data.AsSpan(startIndex, elementCount));

            fixed (byte* p = bytes)
                SetDataPointerEXT(0, (IntPtr)p, bytes.Length, SetDataOptions.Discard);
        }

        public void SetData<T>(T[] data) where T : struct => SetData(data, 0, data.Length);

        private Chunk Take(int vertices)
        {
            int capacity = Math.Min(_capacity, Mathf.NextPowerOfTwo(Math.Max(vertices, SmallestMesh)));
            int frame = Time.frameCount;

            if (!_used.TryGetValue(capacity, out Queue<Chunk> pool))
                _used[capacity] = pool = new Queue<Chunk>();

            Chunk chunk;

            if (pool.Count > 0 && frame - pool.Peek().Frame > FramesInUse)
            {
                chunk = pool.Dequeue();
            }
            else
            {
                chunk = new Chunk
                {
                    Mesh = new Mesh { name = "TazUO sprites", hideFlags = HideFlags.HideAndDontSave },
                    Capacity = capacity
                };
                chunk.Mesh.MarkDynamic();
                chunk.Mesh.SetVertexBufferParams(capacity, _layout);
                chunk.Mesh.bounds = new Bounds(UnityEngine.Vector3.zero, UnityEngine.Vector3.one * 1e6f);
            }

            chunk.Frame = frame;
            pool.Enqueue(chunk);
            return chunk;
        }

        internal void Draw(IndexBuffer indices, int baseVertex, int vertexCount, int startIndex, int indexCount)
        {
            Chunk chunk = _current;

            if (chunk == null)
                return;

            int needed = startIndex + indexCount;

            if (chunk.Indices != indices || chunk.IndexVersion != indices.Version || chunk.IndexCount < needed)
            {
                // Two triangles for every four corners; more only if a draw asks for it
                int count = Math.Min(indices.Data.Length, Math.Max(needed, chunk.Capacity / 4 * 6));
                chunk.Mesh.SetIndexBufferParams(count, IndexFormat.UInt16);
                chunk.Mesh.SetIndexBufferData(indices.Data, 0, 0, count, NoChecks);
                chunk.Mesh.subMeshCount = 1;
                chunk.Indices = indices;
                chunk.IndexVersion = indices.Version;
                chunk.IndexCount = count;
            }

            chunk.Mesh.SetSubMesh(0, new SubMeshDescriptor(startIndex, indexCount, MeshTopology.Triangles)
            {
                baseVertex = baseVertex - chunk.FirstVertex,
                firstVertex = 0,
                vertexCount = vertexCount
            }, NoChecks);

            UGraphics.DrawMeshNow(chunk.Mesh, Matrix4x4.identity, 0);
        }

        public override void Dispose()
        {
            foreach (Queue<Chunk> pool in _used.Values)
            {
                foreach (Chunk chunk in pool)
                    UnityEngine.Object.Destroy(chunk.Mesh);
            }

            if (_upload.IsCreated)
                _upload.Dispose();

            _used.Clear();
            _current = null;
            IsDisposed = true;
        }
    }

    public class DynamicVertexBuffer : VertexBuffer
    {
        public DynamicVertexBuffer(GraphicsDevice device, VertexDeclaration declaration, int count, BufferUsage usage) : base(device, declaration, count, usage) { }
        public DynamicVertexBuffer(GraphicsDevice device, Type type, int count, BufferUsage usage) : base(device, type, count, usage) { }
    }
}
