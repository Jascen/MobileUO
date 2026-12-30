// MobileUO: XNA's graphics device on top of Unity. TazUO's own batcher and effects run on it unmodified.
//
// Textures and render targets keep XNA's layout: row 0 is the top row, and V = 0 samples it.
// Everything, including the "back buffer", is drawn into a render texture; Present() shows it.

using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Rendering;
using UGraphics = UnityEngine.Graphics;

namespace Microsoft.Xna.Framework.Graphics
{
    public enum GraphicsProfile
    {
        Reach,
        HiDef
    }

    public sealed class GraphicsAdapter
    {
        public static GraphicsAdapter DefaultAdapter { get; } = new GraphicsAdapter();
        public bool IsProfileSupported(GraphicsProfile profile) => true;
    }

    public sealed class SamplerStateCollection
    {
        private readonly SamplerState[] _items = new SamplerState[16];

        internal SamplerStateCollection() => Array.Fill(_items, SamplerState.LinearWrap);

        public SamplerState this[int index]
        {
            get => _items[index];
            set => _items[index] = value;
        }
    }

    public sealed class TextureCollection
    {
        private readonly Texture[] _items = new Texture[16];

        public Texture this[int index]
        {
            get => _items[index];
            set => _items[index] = value;
        }
    }

    public struct RenderTargetBinding
    {
        public RenderTargetBinding(RenderTarget2D target) => RenderTarget = target;
        public Texture RenderTarget { get; }
        public static implicit operator RenderTargetBinding(RenderTarget2D target) => new RenderTargetBinding(target);
    }

    public class GraphicsDevice : IDisposable
    {
        private static readonly int ViewportId = Shader.PropertyToID("_XnaViewport");
        private static readonly int ScissorId = Shader.PropertyToID("_XnaScissor");
        private static readonly int TargetId = Shader.PropertyToID("_XnaTarget");
        private static readonly int[] TextureIds =
        {
            Shader.PropertyToID("_Texture0"), Shader.PropertyToID("_Texture1"),
            Shader.PropertyToID("_Texture2"), Shader.PropertyToID("_Texture3")
        };

        private readonly PresentationParameters _presentation = new PresentationParameters();
        private RenderTexture _backBuffer;
        private RenderTarget2D _target;
        private VertexBuffer _vertices;

        public GraphicsDevice()
        {
            _presentation.RenderTargetUsage = RenderTargetUsage.DiscardContents;
            _presentation.BackBufferFormat = SurfaceFormat.Color;
            _presentation.DepthStencilFormat = DepthFormat.Depth24Stencil8;
            ResetViewport();
        }

        /// <summary>The effect pass applied last; draws use it.</summary>
        internal Effect CurrentEffect { get; set; }
        internal int CurrentPass { get; set; }

        public GraphicsAdapter Adapter => GraphicsAdapter.DefaultAdapter;
        public PresentationParameters PresentationParameters => _presentation;
        public Viewport Viewport { get; set; }
        public Rectangle ScissorRectangle { get; set; }
        public Color BlendFactor { get; set; } = Color.White;
        public BlendState BlendState { get; set; } = BlendState.Opaque;
        public DepthStencilState DepthStencilState { get; set; } = DepthStencilState.Default;
        public RasterizerState RasterizerState { get; set; } = new RasterizerState();
        public SamplerStateCollection SamplerStates { get; } = new SamplerStateCollection();
        public TextureCollection Textures { get; } = new TextureCollection();
        public IndexBuffer Indices { get; set; }

        private int TargetWidth => _target?.Width ?? _presentation.BackBufferWidth;
        private int TargetHeight => _target?.Height ?? _presentation.BackBufferHeight;

        internal RenderTexture BackBuffer
        {
            get
            {
                int width = Math.Max(1, _presentation.BackBufferWidth), height = Math.Max(1, _presentation.BackBufferHeight);

                if (_backBuffer == null || _backBuffer.width != width || _backBuffer.height != height)
                {
                    if (_backBuffer != null)
                    {
                        _backBuffer.Release();
                        UnityEngine.Object.Destroy(_backBuffer);
                    }

                    _backBuffer = RenderTarget2D.Create(width, height);
                    _backBuffer.name = "TazUO back buffer";
                }

                return _backBuffer;
            }
        }

        internal void ResizeBackBuffer(int width, int height)
        {
            if (width <= 0 || height <= 0 || (width == _presentation.BackBufferWidth && height == _presentation.BackBufferHeight))
                return;

            _presentation.BackBufferWidth = width;
            _presentation.BackBufferHeight = height;

            if (_target == null)
                ResetViewport();
        }

        private void ResetViewport()
        {
            Viewport = new Viewport(0, 0, TargetWidth, TargetHeight);
            ScissorRectangle = new Rectangle(0, 0, TargetWidth, TargetHeight);
        }

        /// <summary>Call before drawing a frame: Unity may have bound its own target since the last one.</summary>
        internal void BeginFrame()
        {
            _target = null;
            ResetViewport();
            BindTarget();
        }

        /// <summary>Copies the finished frame to the screen. Unity stores images bottom row first, hence the flip.</summary>
        /// <param name="lift">Moves the picture up by this many pixels, to clear the on-screen keyboard.</param>
        internal void Present(RenderTexture destination = null, int lift = 0)
        {
            UGraphics.Blit(BackBuffer, destination, new UnityEngine.Vector2(1, -1), new UnityEngine.Vector2(0, 1 + (float)lift / BackBuffer.height));

            if (lift <= 0)
                return;

            // Below a raised picture its last row would repeat, and show while the keyboard slides in
            UGraphics.SetRenderTarget(destination);
            GL.Viewport(new Rect(0, 0, BackBuffer.width, lift));
            GL.Clear(false, true, UnityEngine.Color.black);
            GL.Viewport(new Rect(0, 0, BackBuffer.width, BackBuffer.height));
        }

        private void BindTarget()
        {
            RenderTexture texture = _target != null ? (RenderTexture)_target.UnityTexture : BackBuffer;
            UGraphics.SetRenderTarget(texture);
        }

        public void SetRenderTarget(RenderTarget2D target)
        {
            _target = target;
            BindTarget();
            ResetViewport();

            // XNA promises nothing about old contents here. Clearing also spares phone GPUs a reload.
            if (target != null && target.RenderTargetUsage == RenderTargetUsage.DiscardContents)
                GL.Clear(true, true, UnityEngine.Color.clear);
        }

        public void SetRenderTargets(params RenderTargetBinding[] targets) =>
            SetRenderTarget(targets == null || targets.Length == 0 ? null : (RenderTarget2D)targets[0].RenderTarget);

        public RenderTargetBinding[] GetRenderTargets() =>
            _target == null ? Array.Empty<RenderTargetBinding>() : new[] { new RenderTargetBinding(_target) };

        public void Clear(Color color) =>
            Clear(ClearOptions.Target | ClearOptions.DepthBuffer | ClearOptions.Stencil, color.ToVector4(), 1f, 0);

        public void Clear(ClearOptions options, Color color, float depth, int stencil) =>
            Clear(options, color.ToVector4(), depth, stencil);

        public void Clear(ClearOptions options, Vector4 color, float depth, int stencil) =>
            GL.Clear((options & (ClearOptions.DepthBuffer | ClearOptions.Stencil)) != 0, (options & ClearOptions.Target) != 0,
                new UnityEngine.Color(color.X, color.Y, color.Z, color.W), depth);

        public void SetVertexBuffer(VertexBuffer buffer) => _vertices = buffer;

        public void DrawIndexedPrimitives(PrimitiveType type, int baseVertex, int minVertexIndex, int numVertices, int startIndex, int primitiveCount)
        {
            if (type != PrimitiveType.TriangleList)
                throw new NotSupportedException($"{type} drawing isn't supported.");

            if (primitiveCount <= 0 || CurrentEffect == null || _vertices == null || Indices == null)
                return;

            TextureUploads.Flush();
            Material material = CurrentEffect.Material;
            int width = TargetWidth, height = TargetHeight;
            Viewport view = Viewport;

            // Clipping happens in the shader, where it works alike on every graphics API
            int left = Math.Max(0, view.X), top = Math.Max(0, view.Y);
            int right = Math.Min(width, view.X + view.Width), bottom = Math.Min(height, view.Y + view.Height);

            if (RasterizerState != null && RasterizerState.ScissorTestEnable)
            {
                Rectangle scissor = ScissorRectangle;
                left = Math.Max(left, scissor.X);
                top = Math.Max(top, scissor.Y);
                right = Math.Min(right, scissor.X + scissor.Width);
                bottom = Math.Min(bottom, scissor.Y + scissor.Height);
            }

            if (right <= left || bottom <= top)
                return;

            material.SetVector(ViewportId, new UnityEngine.Vector4(view.X, view.Y, view.Width, view.Height));
            material.SetVector(ScissorId, new UnityEngine.Vector4(left, top, right, bottom));
            material.SetVector(TargetId, new UnityEngine.Vector4(width, height, 0, 0));

            for (int i = 0; i < TextureIds.Length; i++)
            {
                UnityEngine.Texture texture = Textures[i]?.UnityTexture;

                if (texture == null)
                    continue;

                ApplySampler(texture, SamplerStates[i]);
                material.SetTexture(TextureIds[i], texture);
            }

            RenderStates.Apply(material, BlendState ?? BlendState.Opaque, DepthStencilState ?? DepthStencilState.None);

            if (material.SetPass(CurrentPass))
                _vertices.Draw(Indices, baseVertex, numVertices, startIndex, primitiveCount * 3);
        }

        private static void ApplySampler(UnityEngine.Texture texture, SamplerState sampler)
        {
            FilterMode filter = sampler.Filter == TextureFilter.Point ? FilterMode.Point : FilterMode.Bilinear;
            int anisotropy = sampler.Filter == TextureFilter.Anisotropic ? 4 : 1;

            if (texture.filterMode != filter)
                texture.filterMode = filter;

            if (texture.anisoLevel != anisotropy)
                texture.anisoLevel = anisotropy;

            TextureWrapMode u = Wrap(sampler.AddressU), v = Wrap(sampler.AddressV);

            if (texture.wrapModeU != u)
                texture.wrapModeU = u;

            if (texture.wrapModeV != v)
                texture.wrapModeV = v;
        }

        private static TextureWrapMode Wrap(TextureAddressMode mode) => mode switch
        {
            TextureAddressMode.Wrap => TextureWrapMode.Repeat,
            TextureAddressMode.Mirror => TextureWrapMode.Mirror,
            TextureAddressMode.MirrorOnce => TextureWrapMode.MirrorOnce,
            _ => TextureWrapMode.Clamp
        };

        public void GetBackBufferData<T>(T[] data) where T : struct =>
            Texture2D.Read(BackBuffer, null, data, 0, data.Length);

        public void GetBackBufferData<T>(Rectangle? rect, T[] data, int startIndex, int elementCount) where T : struct =>
            Texture2D.Read(BackBuffer, rect, data, startIndex, elementCount);

        public void Dispose()
        {
            if (_backBuffer != null)
            {
                _backBuffer.Release();
                UnityEngine.Object.Destroy(_backBuffer);
                _backBuffer = null;
            }
        }
    }

    /// <summary>Turns XNA's state objects into the shader properties the TazUO shaders read their states from.</summary>
    internal static class RenderStates
    {
        private static int Id(string name) => Shader.PropertyToID(name);

        private static readonly int SrcColor = Id("_SrcColor"), DstColor = Id("_DstColor"), OpColor = Id("_OpColor");
        private static readonly int SrcAlpha = Id("_SrcAlpha"), DstAlpha = Id("_DstAlpha"), OpAlpha = Id("_OpAlpha");
        private static readonly int Mask = Id("_ColorMask"), ZTest = Id("_ZTest"), ZWrite = Id("_ZWrite");
        private static readonly int StencilComp = Id("_StencilComp"), StencilRef = Id("_StencilRef");
        private static readonly int StencilRead = Id("_StencilRead"), StencilWrite = Id("_StencilWrite");
        private static readonly int StencilPass = Id("_StencilPass"), StencilFail = Id("_StencilFail"), StencilZFail = Id("_StencilZFail");

        public static void Apply(Material m, BlendState blend, DepthStencilState depth)
        {
            m.SetFloat(SrcColor, Factor(blend.ColorSourceBlend));
            m.SetFloat(DstColor, Factor(blend.ColorDestinationBlend));
            m.SetFloat(OpColor, Operation(blend.ColorBlendFunction));
            m.SetFloat(SrcAlpha, Factor(blend.AlphaSourceBlend));
            m.SetFloat(DstAlpha, Factor(blend.AlphaDestinationBlend));
            m.SetFloat(OpAlpha, Operation(blend.AlphaBlendFunction));

            // XNA counts channels from red, Unity from alpha
            ColorWriteChannels c = blend.ColorWriteChannels;
            m.SetFloat(Mask, ((c & ColorWriteChannels.Red) != 0 ? 8 : 0) | ((c & ColorWriteChannels.Green) != 0 ? 4 : 0) |
                             ((c & ColorWriteChannels.Blue) != 0 ? 2 : 0) | ((c & ColorWriteChannels.Alpha) != 0 ? 1 : 0));

            // Both libraries number comparisons the same way
            m.SetFloat(ZTest, depth.DepthBufferEnable ? (int)depth.DepthBufferFunction : (int)UnityEngine.Rendering.CompareFunction.Always);
            m.SetFloat(ZWrite, depth.DepthBufferEnable && depth.DepthBufferWriteEnable ? 1 : 0);

            bool stencil = depth.StencilEnable;
            m.SetFloat(StencilComp, stencil ? (int)depth.StencilFunction : (int)UnityEngine.Rendering.CompareFunction.Always);
            m.SetFloat(StencilRef, stencil ? depth.ReferenceStencil & 255 : 0);
            m.SetFloat(StencilRead, stencil ? depth.StencilMask & 255 : 255);
            m.SetFloat(StencilWrite, stencil ? depth.StencilWriteMask & 255 : 0);
            m.SetFloat(StencilPass, stencil ? Stencil(depth.StencilPass) : 0);
            m.SetFloat(StencilFail, stencil ? Stencil(depth.StencilFail) : 0);
            m.SetFloat(StencilZFail, stencil ? Stencil(depth.StencilDepthBufferFail) : 0);
        }

        private static int Factor(Blend blend) => (int)(blend switch
        {
            Blend.Zero => BlendMode.Zero,
            Blend.One => BlendMode.One,
            Blend.SourceColor => BlendMode.SrcColor,
            Blend.InverseSourceColor => BlendMode.OneMinusSrcColor,
            Blend.SourceAlpha => BlendMode.SrcAlpha,
            Blend.InverseSourceAlpha => BlendMode.OneMinusSrcAlpha,
            Blend.DestinationAlpha => BlendMode.DstAlpha,
            Blend.InverseDestinationAlpha => BlendMode.OneMinusDstAlpha,
            Blend.DestinationColor => BlendMode.DstColor,
            Blend.InverseDestinationColor => BlendMode.OneMinusDstColor,
            Blend.SourceAlphaSaturation => BlendMode.SrcAlphaSaturate,
            _ => throw new NotSupportedException($"Blend {blend} isn't supported.")
        });

        private static int Operation(BlendFunction function) => (int)(function switch
        {
            BlendFunction.Subtract => BlendOp.Subtract,
            BlendFunction.ReverseSubtract => BlendOp.ReverseSubtract,
            BlendFunction.Min => BlendOp.Min,
            BlendFunction.Max => BlendOp.Max,
            _ => BlendOp.Add
        });

        private static int Stencil(StencilOperation operation) => (int)(operation switch
        {
            StencilOperation.Zero => StencilOp.Zero,
            StencilOperation.Replace => StencilOp.Replace,
            StencilOperation.IncrementSaturation => StencilOp.IncrementSaturate,
            StencilOperation.DecrementSaturation => StencilOp.DecrementSaturate,
            StencilOperation.Invert => StencilOp.Invert,
            StencilOperation.Increment => StencilOp.IncrementWrap,
            StencilOperation.Decrement => StencilOp.DecrementWrap,
            _ => StencilOp.Keep
        });
    }
}
