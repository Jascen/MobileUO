// MobileUO: XNA's streaming sound on a Unity AudioSource. TazUO queues several buffers at a time.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using UnityEngine;

namespace Microsoft.Xna.Framework.Audio
{
    /// <summary>TazUO only sets the volume; the asset library names the type.</summary>
    public sealed class SoundEffect
    {
        private SoundEffect() { }

        public static float MasterVolume
        {
            get => AudioListener.volume;
            set => AudioListener.volume = value;
        }

        public static SoundEffect FromStream(Stream stream) => throw new NotSupportedException("Sound files aren't loaded this way.");
    }

    public class DynamicSoundEffectInstance : IDisposable
    {
        private static readonly Stack<AudioSource> Pool = new Stack<AudioSource>();
        private static readonly List<DynamicSoundEffectInstance> Active = new List<DynamicSoundEffectInstance>();
        private static GameObject _host;

        private readonly object _lock = new object();
        private readonly Queue<short[]> _buffers = new Queue<short[]>();
        private readonly int _sampleRate;
        private readonly int _channels;
        private AudioSource _source;
        private AudioClip _clip;
        private int _position;
        private int _silentSince;
        private float _volume = 1f;

        public DynamicSoundEffectInstance(int sampleRate, AudioChannels channels)
        {
            _sampleRate = sampleRate;
            _channels = channels == AudioChannels.Stereo ? 2 : 1;
        }

        public event EventHandler<EventArgs> BufferNeeded;

        public bool IsDisposed { get; private set; }
        public SoundState State { get; private set; } = SoundState.Stopped;

        public int PendingBufferCount
        {
            get
            {
                lock (_lock)
                    return _buffers.Count;
            }
        }

        public float Volume
        {
            get => _volume;
            set
            {
                _volume = value;

                if (_source != null)
                    _source.volume = value;
            }
        }

        public void SubmitBuffer(byte[] buffer) => SubmitBuffer(buffer, 0, buffer.Length);

        public void SubmitBuffer(byte[] buffer, int offset, int count)
        {
            var samples = new short[count / 2];
            Buffer.BlockCopy(buffer, offset, samples, 0, samples.Length * 2);

            lock (_lock)
                _buffers.Enqueue(samples);

            // Data arrived after the source was handed back
            if (State == SoundState.Playing && _source == null)
                UnityMainThreadDispatcher.Dispatch(Start);
        }

        public void Play()
        {
            if (State == SoundState.Playing || IsDisposed)
                return;

            State = SoundState.Playing;
            UnityMainThreadDispatcher.Dispatch(Start);
        }

        private void Start()
        {
            if (State != SoundState.Playing || _source != null)
                return;

            while (Pool.Count > 0 && _source == null)
                _source = Pool.Pop();

            if (_source == null)
            {
                if (_host == null)
                {
                    _host = new GameObject("TazUO sound");
                    UnityEngine.Object.DontDestroyOnLoad(_host);
                }

                _source = _host.AddComponent<AudioSource>();
            }

            // One second, looped: Unity keeps asking for samples until Stop
            _clip = AudioClip.Create("TazUO", _sampleRate, _channels, _sampleRate, true, Read);
            _source.clip = _clip;
            _source.loop = true;
            _source.volume = _volume;
            _source.Play();
            _silentSince = 0;
            Active.Add(this);
        }

        /// <summary>Runs on Unity's audio thread.</summary>
        private void Read(float[] data)
        {
            int written = 0;

            lock (_lock)
            {
                while (written < data.Length && _buffers.Count > 0)
                {
                    short[] buffer = _buffers.Peek();
                    int count = Math.Min(data.Length - written, buffer.Length - _position);

                    for (int i = 0; i < count; i++)
                        data[written + i] = buffer[_position + i] / 32768f;

                    written += count;
                    _position += count;

                    if (_position >= buffer.Length)
                    {
                        _buffers.Dequeue();
                        _position = 0;
                    }
                }
            }

            Array.Clear(data, written, data.Length - written);
        }

        /// <summary>Called once a frame. XNA asks for more data on the game thread, not the audio thread.</summary>
        internal static void UpdateAll()
        {
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                // A handler may stop several sounds at once
                if (i < Active.Count)
                    Active[i].Update();
            }
        }

        private void Update()
        {
            if (PendingBufferCount <= 2)
                BufferNeeded?.Invoke(this, EventArgs.Empty);

            if (_source == null)
                return;

            if (PendingBufferCount > 0)
            {
                _silentSince = 0;
                return;
            }

            // Finished: once Unity's own buffer has played out, hand the source to the next sound
            if (_silentSince == 0)
                _silentSince = Environment.TickCount;
            else if (Environment.TickCount - _silentSince > 1500)
                Release();
        }

        public void Stop()
        {
            State = SoundState.Stopped;

            lock (_lock)
            {
                _buffers.Clear();
                _position = 0;
            }

            UnityMainThreadDispatcher.Dispatch(Release);
        }

        private void Release()
        {
            Active.Remove(this);

            if (_source != null)
            {
                _source.Stop();
                _source.clip = null;
                Pool.Push(_source);
                _source = null;
            }

            if (_clip != null)
            {
                UnityEngine.Object.Destroy(_clip);
                _clip = null;
            }
        }

        public TimeSpan GetSampleDuration(int sizeInBytes) =>
            TimeSpan.FromSeconds(sizeInBytes / 2.0 / _channels / _sampleRate);

        public void Dispose()
        {
            if (IsDisposed)
                return;

            Stop();
            IsDisposed = true;
        }
    }
}
