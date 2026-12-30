// MobileUO: XNA effects backed by Unity shaders. TazUO's compiled .fxc files can't run in Unity, so each
// effect class uses the shader of the same name in Assets/Resources/TazUO.

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Microsoft.Xna.Framework.Graphics
{
    public class EffectParameter
    {
        private readonly Effect _effect;
        private readonly int _id;

        internal EffectParameter(Effect effect, string name)
        {
            _effect = effect;
            _id = Shader.PropertyToID(name);
            Name = name;
        }

        public string Name { get; }

        public void SetValue(float value) => _effect.Material.SetFloat(_id, value);
        public void SetValue(int value) => _effect.Material.SetFloat(_id, value);
        public void SetValue(bool value) => _effect.Material.SetFloat(_id, value ? 1 : 0);
        public void SetValue(Vector2 v) => _effect.Material.SetVector(_id, new UnityEngine.Vector4(v.X, v.Y, 0, 0));
        public void SetValue(Vector3 v) => _effect.Material.SetVector(_id, new UnityEngine.Vector4(v.X, v.Y, v.Z, 0));
        public void SetValue(Vector4 v) => _effect.Material.SetVector(_id, new UnityEngine.Vector4(v.X, v.Y, v.Z, v.W));
        public void SetValue(Texture value) => _effect.Material.SetTexture(_id, value?.UnityTexture);

        /// <summary>XNA multiplies row vectors, Unity column vectors, so the matrix is transposed.</summary>
        public void SetValue(Matrix m) => _effect.Material.SetMatrix(_id, new Matrix4x4(
            new UnityEngine.Vector4(m.M11, m.M12, m.M13, m.M14), new UnityEngine.Vector4(m.M21, m.M22, m.M23, m.M24),
            new UnityEngine.Vector4(m.M31, m.M32, m.M33, m.M34), new UnityEngine.Vector4(m.M41, m.M42, m.M43, m.M44)));
    }

    public sealed class EffectParameterCollection
    {
        private readonly Dictionary<string, EffectParameter> _items = new Dictionary<string, EffectParameter>();
        private readonly Effect _effect;

        internal EffectParameterCollection(Effect effect) => _effect = effect;

        /// <summary>
        /// XNA gives null for a name the shader lacks. Unity can't say, since it only lists parameters that
        /// have a default, so every name gets one; setting an unknown one does nothing.
        /// </summary>
        public EffectParameter this[string name]
        {
            get
            {
                if (!_items.TryGetValue(name, out EffectParameter parameter))
                    _items[name] = parameter = new EffectParameter(_effect, name);

                return parameter;
            }
        }
    }

    public sealed class EffectPass
    {
        private readonly Effect _effect;
        private readonly int _index;

        internal EffectPass(Effect effect, int index)
        {
            _effect = effect;
            _index = index;
        }

        public string Name => _effect.Material.GetPassName(_index);

        public void Apply()
        {
            _effect.OnApply();
            _effect.GraphicsDevice.CurrentEffect = _effect;
            _effect.GraphicsDevice.CurrentPass = _index;
        }
    }

    public sealed class EffectPassCollection : IEnumerable<EffectPass>
    {
        private readonly List<EffectPass> _items = new List<EffectPass>();

        internal EffectPassCollection(EffectPass pass) => _items.Add(pass);

        public int Count => _items.Count;
        public EffectPass this[int index] => _items[index];
        public List<EffectPass>.Enumerator GetEnumerator() => _items.GetEnumerator();
        IEnumerator<EffectPass> IEnumerable<EffectPass>.GetEnumerator() => _items.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => _items.GetEnumerator();
    }

    public sealed class EffectTechnique
    {
        internal EffectTechnique(Effect effect, int pass) => Passes = new EffectPassCollection(new EffectPass(effect, pass));
        public EffectPassCollection Passes { get; }
    }

    /// <summary>
    /// TazUO's techniques have one pass each, so a technique is a Unity pass of the same name. A shader with only one
    /// technique leaves its pass without a name.
    /// </summary>
    public sealed class EffectTechniqueCollection
    {
        private readonly Effect _effect;
        private readonly EffectTechnique[] _items;

        internal EffectTechniqueCollection(Effect effect)
        {
            _effect = effect;
            _items = new EffectTechnique[effect.Material.passCount];

            for (int i = 0; i < _items.Length; i++)
                _items[i] = new EffectTechnique(effect, i);
        }

        public int Count => _items.Length;
        public EffectTechnique this[int index] => _items[index];

        public EffectTechnique this[string name]
        {
            get
            {
                if (_items.Length == 1)
                    return _items[0];

                int pass = _effect.Material.FindPass(name);

                // XNA gives null, which would only fail later, while drawing
                return pass >= 0 ? _items[pass] : throw new KeyNotFoundException($"{_effect.Material.shader.name} has no pass named {name}.");
            }
        }
    }

    public class Effect : GraphicsResource
    {
        /// <param name="code">TazUO's compiled shader, which Unity can't use; the class name picks the Unity one.</param>
        public Effect(GraphicsDevice device, byte[] code) : base(device)
        {
            string name = "TazUO/" + GetType().Name;
            Shader shader = Resources.Load<Shader>(name);

            if (shader == null)
                throw new NotSupportedException($"The shader Assets/Resources/{name}.shader is missing.");

            Material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            Parameters = new EffectParameterCollection(this);
            Techniques = new EffectTechniqueCollection(this);
            CurrentTechnique = Techniques[0];
        }

        internal Material Material { get; private set; }
        public EffectParameterCollection Parameters { get; }
        public EffectTechniqueCollection Techniques { get; }
        public EffectTechnique CurrentTechnique { get; set; }
        public bool IsDisposed { get; private set; }
        public string Name { get; set; }

        protected internal virtual void OnApply() { }

        public override void Dispose()
        {
            if (IsDisposed)
                return;

            IsDisposed = true;
            UnityEngine.Object.Destroy(Material);
            GC.SuppressFinalize(this);
        }
    }

    /// <summary>Only desktop plugins draw with this, and phones can't load those.</summary>
    public class BasicEffect : Effect
    {
        public BasicEffect(GraphicsDevice device) : base(device, null) { }
        public Matrix World { get; set; }
        public Matrix View { get; set; }
        public Matrix Projection { get; set; }
        public bool TextureEnabled { get; set; }
        public Texture2D Texture { get; set; }
        public bool VertexColorEnabled { get; set; }
    }
}
