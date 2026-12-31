// MobileUO: XNA's game loop, driven by Unity instead of running its own.

using System;
using Microsoft.Xna.Framework.Graphics;
using UnityEngine;

namespace Microsoft.Xna.Framework
{
    public class GraphicsDeviceInformation
    {
        public PresentationParameters PresentationParameters { get; set; }
    }

    public class PreparingDeviceSettingsEventArgs : EventArgs
    {
        public PreparingDeviceSettingsEventArgs(GraphicsDeviceInformation information) => GraphicsDeviceInformation = information;
        public GraphicsDeviceInformation GraphicsDeviceInformation { get; }
    }

    public class GraphicsDeviceManager
    {
        public static readonly int DefaultBackBufferWidth = 800;
        public static readonly int DefaultBackBufferHeight = 480;

        private readonly Game _game;
        private bool _prepared;

        public GraphicsDeviceManager(Game game)
        {
            _game = game;
            PreferredBackBufferWidth = game.Window.ClientBounds.Width;
            PreferredBackBufferHeight = game.Window.ClientBounds.Height;
        }

        public event EventHandler<PreparingDeviceSettingsEventArgs> PreparingDeviceSettings;

        public GraphicsDevice GraphicsDevice => _game.GraphicsDevice;
        public GraphicsProfile GraphicsProfile { get; set; }
        public int PreferredBackBufferWidth { get; set; }
        public int PreferredBackBufferHeight { get; set; }
        public bool IsFullScreen { get; set; }
        public DepthFormat PreferredDepthStencilFormat { get; set; }
        public bool SynchronizeWithVerticalRetrace { get; set; }

        public void ApplyChanges()
        {
            if (!_prepared)
            {
                _prepared = true;
                PreparingDeviceSettings?.Invoke(this, new PreparingDeviceSettingsEventArgs(
                    new GraphicsDeviceInformation { PresentationParameters = GraphicsDevice.PresentationParameters }));
            }

            // A phone's window is always the whole screen, whatever size TazUO asks for
            Rectangle window = _game.Window.ClientBounds;
            PreferredBackBufferWidth = window.Width;
            PreferredBackBufferHeight = window.Height;
            GraphicsDevice.ResizeBackBuffer(window.Width, window.Height);
        }
    }

    public abstract class GameWindow
    {
        private string _title = string.Empty;

        public event EventHandler<EventArgs> ClientSizeChanged;

        public string Title
        {
            get => _title;
            set => _title = value ?? string.Empty;
        }

        public abstract bool AllowUserResizing { get; set; }
        public abstract Rectangle ClientBounds { get; }
        public abstract IntPtr Handle { get; }

        protected void OnClientSizeChanged() => ClientSizeChanged?.Invoke(this, EventArgs.Empty);
    }

    internal sealed class UnityGameWindow : GameWindow
    {
        private Rectangle _bounds = new Rectangle(0, 0, Screen.width, Screen.height);

        public override bool AllowUserResizing { get; set; }
        public override Rectangle ClientBounds => _bounds;

        /// <summary>There is one window; any value but zero tells TazUO it exists.</summary>
        public override IntPtr Handle => (IntPtr)1;

        /// <summary>Notices rotation, split screen and editor resizing.</summary>
        internal void CheckSize()
        {
            if (Screen.width == _bounds.Width && Screen.height == _bounds.Height)
                return;

            _bounds = new Rectangle(0, 0, Screen.width, Screen.height);
            OnClientSizeChanged();
        }
    }

    public class Game : IDisposable
    {
        private readonly UnityGameWindow _window = new UnityGameWindow();
        private readonly GameTime _time = new GameTime();
        private GraphicsDevice _device;
        private TimeSpan _total;
        private bool _active = true;
        private bool _suppressDraw;
        private bool _disposed;

        public event EventHandler<EventArgs> Activated;
        public event EventHandler<EventArgs> Deactivated;
        public event EventHandler<EventArgs> Disposed;
        public event EventHandler<EventArgs> Exiting;

        public GameWindow Window => _window;
        public GraphicsDevice GraphicsDevice => _device ??= new GraphicsDevice();
        public bool IsFixedTimeStep { get; set; }
        public bool IsMouseVisible { get; set; }
        public TimeSpan TargetElapsedTime { get; set; } = TimeSpan.FromSeconds(1 / 60.0);
        public TimeSpan InactiveSleepTime { get; set; }

        /// <summary>How many frames were drawn. TazUO skips some, to keep to its own frame rate.</summary>
        internal int FramesDrawn { get; private set; }

        /// <summary>True once TazUO has asked to close.</summary>
        internal bool HasExited { get; private set; }

        public bool IsActive
        {
            get => _active;
            internal set
            {
                if (_active == value)
                    return;

                _active = value;

                if (value)
                    OnActivated(this, EventArgs.Empty);
                else
                    OnDeactivated(this, EventArgs.Empty);
            }
        }

        /// <summary>Starts the game and returns. Unity then calls <see cref="Tick"/> once per frame.</summary>
        public void Run()
        {
            Initialize();
            BeginRun();
        }

        /// <param name="beforeDraw">Runs once the frame is updated, so that it can move things before they are seen.</param>
        internal void Tick(float seconds, Action beforeDraw = null)
        {
            if (HasExited)
                return;

            _window.CheckSize();
            Audio.DynamicSoundEffectInstance.UpdateAll();

            TimeSpan elapsed = TimeSpan.FromSeconds(seconds);
            _total += elapsed;
            _time.Set(TimeSpan.Zero, TimeSpan.Zero, _total, elapsed, false);
            Update(_time);

            if (HasExited)
                return;

            if (_suppressDraw)
            {
                _suppressDraw = false;
                return;
            }

            if (!BeginDraw())
                return;

            beforeDraw?.Invoke();
            GraphicsDevice.BeginFrame();
            Draw(_time);
            EndDraw();
            FramesDrawn++;
        }

        public void Exit()
        {
            if (HasExited)
                return;

            HasExited = true;
            OnExiting(this, EventArgs.Empty);
            UnloadContent();
        }

        public void SuppressDraw() => _suppressDraw = true;

        protected virtual void Initialize() => LoadContent();
        protected virtual void LoadContent() { }
        protected virtual void UnloadContent() { }
        protected virtual void BeginRun() { }
        protected virtual void EndRun() { }
        protected virtual bool BeginDraw() => true;
        protected virtual void EndDraw() { }
        protected virtual void Update(GameTime gameTime) { }
        protected virtual void Draw(GameTime gameTime) { }
        protected virtual void OnActivated(object sender, EventArgs args) => Activated?.Invoke(sender, args);
        protected virtual void OnDeactivated(object sender, EventArgs args) => Deactivated?.Invoke(sender, args);
        protected virtual void OnExiting(object sender, EventArgs args) => Exiting?.Invoke(sender, args);

        protected virtual void Dispose(bool disposing)
        {
            if (_disposed)
                return;

            _disposed = true;
            _device?.Dispose();
            Disposed?.Invoke(this, EventArgs.Empty);
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }
    }
}
