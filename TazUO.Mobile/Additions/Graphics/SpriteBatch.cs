// MobileUO: XNA's SpriteBatch, used by Myra. It draws through TazUO's own sprite shader:
// mode 4 multiplies the texture by the vertex normal, which carries the tint, and hue.z is the opacity.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using ClassicUO.Renderer.Effects;

namespace Microsoft.Xna.Framework.Graphics
{
    public enum SpriteSortMode
    {
        Deferred,
        Immediate,
        Texture,
        BackToFront,
        FrontToBack
    }

    public class SpriteBatch : GraphicsResource
    {
        private const int MaxSprites = 2048;
        private const float TintMode = 4f;

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct Vertex
        {
            public Vector3 Position, Normal, TexCoord, Hue;
        }

        private static readonly VertexDeclaration Declaration = new VertexDeclaration(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Vector3, VertexElementUsage.Normal, 0),
            new VertexElement(24, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(36, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 1));

        /// <summary>
        /// What it takes to draw, about 1 MB. Every Myra window has a SpriteBatch of its own but only one draws at a
        /// time, so they borrow this between Begin and End. It also leaves nothing for Dispose to destroy, which Myra
        /// may call from a finalizer, where Unity objects can't be touched.
        /// </summary>
        private sealed class Tools
        {
            public readonly GraphicsDevice Device;
            public readonly Vertex[] Vertices = new Vertex[MaxSprites * 4];
            public readonly DynamicVertexBuffer Buffer;
            public readonly IndexBuffer Indices;
            public readonly BasicUOEffect Effect;

            public Tools(GraphicsDevice device)
            {
                Device = device;
                Buffer = new DynamicVertexBuffer(device, Declaration, MaxSprites * 4, BufferUsage.WriteOnly);
                Indices = new IndexBuffer(device, IndexElementSize.SixteenBits, MaxSprites * 6, BufferUsage.WriteOnly);
                Effect = new BasicUOEffect(device);

                var indices = new ushort[MaxSprites * 6];

                for (int i = 0, v = 0; i < indices.Length; i += 6, v += 4)
                {
                    indices[i] = (ushort)v;
                    indices[i + 1] = (ushort)(v + 1);
                    indices[i + 2] = (ushort)(v + 2);
                    indices[i + 3] = (ushort)(v + 1);
                    indices[i + 4] = (ushort)(v + 3);
                    indices[i + 5] = (ushort)(v + 2);
                }

                Indices.SetData(indices);
            }
        }

        private static readonly Stack<Tools> Spare = new Stack<Tools>();

        private Tools _tools; // only between Begin and End
        private Texture2D _texture;
        private int _count;
        private bool _begun;
        private BlendState _blend;
        private SamplerState _sampler;
        private DepthStencilState _depth;
        private RasterizerState _rasterizer;
        private Effect _custom;
        private Matrix _transform;

        public SpriteBatch(GraphicsDevice device) : base(device) { }

        public void Begin() => Begin(SpriteSortMode.Deferred, null, null, null, null, null, Matrix.Identity);

        public void Begin(SpriteSortMode sort, BlendState blend, SamplerState sampler, DepthStencilState depth, RasterizerState rasterizer) =>
            Begin(sort, blend, sampler, depth, rasterizer, null, Matrix.Identity);

        public void Begin(SpriteSortMode sort, BlendState blend, SamplerState sampler, DepthStencilState depth,
            RasterizerState rasterizer, Effect effect, Matrix transform)
        {
            if (_begun)
                throw new InvalidOperationException("Begin was called twice without End.");

            if (sort != SpriteSortMode.Deferred && sort != SpriteSortMode.Immediate)
                throw new NotSupportedException($"Sprite sorting {sort} isn't supported.");

            // A new device means TazUO was restarted; the old one's tools are no use to it
            while (_tools == null && Spare.Count > 0)
            {
                Tools spare = Spare.Pop();

                if (spare.Device == GraphicsDevice)
                    _tools = spare;
                else
                    Release(spare);
            }

            _tools ??= new Tools(GraphicsDevice);
            _begun = true;
            _blend = blend ?? BlendState.AlphaBlend;
            _sampler = sampler ?? SamplerState.LinearClamp;
            _depth = depth ?? DepthStencilState.None;
            _rasterizer = rasterizer ?? new RasterizerState();
            _custom = effect;
            _transform = transform;
        }

        public void End()
        {
            if (!_begun)
                throw new InvalidOperationException("End was called without Begin.");

            Flush();
            _begun = false;
            Spare.Push(_tools);
            _tools = null;
        }

        public void Draw(Texture2D texture, Vector2 position, Color color) =>
            Draw(texture, position, null, color, 0f, Vector2.Zero, Vector2.One, SpriteEffects.None, 0f);

        public void Draw(Texture2D texture, Vector2 position, Rectangle? source, Color color) =>
            Draw(texture, position, source, color, 0f, Vector2.Zero, Vector2.One, SpriteEffects.None, 0f);

        public void Draw(Texture2D texture, Rectangle destination, Color color) => Draw(texture, destination, null, color);

        public void Draw(Texture2D texture, Rectangle destination, Rectangle? source, Color color)
        {
            Rectangle s = source ?? texture.Bounds;

            if (s.Width != 0 && s.Height != 0)
                Draw(texture, new Vector2(destination.X, destination.Y), s, color, 0f, Vector2.Zero,
                    new Vector2(destination.Width / (float)s.Width, destination.Height / (float)s.Height), SpriteEffects.None, 0f);
        }

        public void Draw(Texture2D texture, Rectangle destination, Rectangle? source, Color color, float rotation, Vector2 origin,
            SpriteEffects effects, float depth)
        {
            Rectangle s = source ?? texture.Bounds;

            if (s.Width != 0 && s.Height != 0)
                Draw(texture, new Vector2(destination.X, destination.Y), s, color, rotation, origin,
                    new Vector2(destination.Width / (float)s.Width, destination.Height / (float)s.Height), effects, depth);
        }

        public void Draw(Texture2D texture, Vector2 position, Rectangle? source, Color color, float rotation, Vector2 origin,
            float scale, SpriteEffects effects, float depth) =>
            Draw(texture, position, source, color, rotation, origin, new Vector2(scale, scale), effects, depth);

        public void Draw(Texture2D texture, Vector2 position, Rectangle? source, Color color, float rotation, Vector2 origin,
            Vector2 scale, SpriteEffects effects, float depth)
        {
            if (!_begun)
                throw new InvalidOperationException("Draw was called before Begin.");

            // A fully transparent tint with colour in it still adds light in XNA; nothing in Myra uses that
            if (texture == null || texture.IsDisposed || color.A == 0)
                return;

            if (_count == MaxSprites || (_texture != null && _texture != texture))
                Flush();

            _texture = texture;

            Rectangle s = source ?? texture.Bounds;
            float width = s.Width * scale.X, height = s.Height * scale.Y;
            float left = -origin.X * scale.X, top = -origin.Y * scale.Y;
            float cos = 1f, sin = 0f;

            if (rotation != 0f)
            {
                cos = (float)Math.Cos(rotation);
                sin = (float)Math.Sin(rotation);
            }

            float u0 = s.X / (float)texture.Width, u1 = (s.X + s.Width) / (float)texture.Width;
            float v0 = s.Y / (float)texture.Height, v1 = (s.Y + s.Height) / (float)texture.Height;

            if ((effects & SpriteEffects.FlipHorizontally) != 0)
                (u0, u1) = (u1, u0);

            if ((effects & SpriteEffects.FlipVertically) != 0)
                (v0, v1) = (v1, v0);

            // Tints arrive multiplied by their opacity and the shader multiplies again, so divide it out
            float a = color.A;
            var tint = new Vector3(color.R / a, color.G / a, color.B / a);
            var hue = new Vector3(0f, TintMode, a / 255f);

            int i = _count++ * 4;
            Set(i, left, top, u0, v0);
            Set(i + 1, left + width, top, u1, v0);
            Set(i + 2, left, top + height, u0, v1);
            Set(i + 3, left + width, top + height, u1, v1);

            void Set(int index, float x, float y, float u, float v)
            {
                ref Vertex vertex = ref _tools.Vertices[index];
                vertex.Position = new Vector3(position.X + x * cos - y * sin, position.Y + x * sin + y * cos, 0f);
                vertex.Normal = tint;
                vertex.TexCoord = new Vector3(u, v, 0f);
                vertex.Hue = hue;
            }
        }

        private unsafe void Flush()
        {
            if (_count == 0)
                return;

            GraphicsDevice device = GraphicsDevice;
            device.BlendState = _blend;
            device.DepthStencilState = _depth;
            device.RasterizerState = _rasterizer;
            device.SamplerStates[0] = _sampler;

            Viewport view = device.Viewport;
            Matrix.CreateOrthographicOffCenter(0f, view.Width, view.Height, 0f, -1f, 1f, out Matrix projection);
            Matrix.Multiply(ref _transform, ref projection, out Matrix matrix);
            _tools.Effect.WorldMatrix.SetValue(Matrix.Identity);
            _tools.Effect.Viewport.SetValue(new Vector2(view.Width, view.Height));
            _tools.Effect.MatrixTransform.SetValue(matrix);

            fixed (Vertex* p = _tools.Vertices)
                _tools.Buffer.SetDataPointerEXT(0, (IntPtr)p, _count * 4 * sizeof(Vertex), SetDataOptions.Discard);

            device.Indices = _tools.Indices;
            device.SetVertexBuffer(_tools.Buffer);

            // Slots 1 and 2 hold TazUO's hue tables and must stay as they are
            device.Textures[0] = _texture;

            foreach (EffectPass pass in (_custom ?? _tools.Effect).CurrentTechnique.Passes)
            {
                pass.Apply();
                device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, _count * 4, 0, _count * 2);
            }

            _count = 0;
            _texture = null;
        }

        private static void Release(Tools tools)
        {
            tools.Buffer.Dispose();
            tools.Effect.Dispose();
        }

        public override void Dispose() { }
    }
}
