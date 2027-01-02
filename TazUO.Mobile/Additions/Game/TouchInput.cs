// MobileUO: turns fingers into what TazUO understands. One finger is the left mouse button, a second finger closes
// the window under the first or pinches to zoom, and a finger that lands on the joystick walks.

using System;
using System.Collections.Generic;
using ClassicUO.Configuration;
using ClassicUO.Game;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Scenes;
using ClassicUO.Game.UI;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.Gumps;
using UnityEngine;
using GamePad = Microsoft.Xna.Framework.Input.GamePad;
using Orientation = Myra.Graphics2D.UI.Orientation;

namespace ClassicUO
{
    using UInput = UnityEngine.Input;

    /// <summary>The joystick's part of MobileUO's menu.</summary>
    public static class TouchSettings
    {
        /// <summary>1 is the usual size.</summary>
        public static float JoystickSize { get; set; } = 1;

        /// <summary>How far to push before walking and running, from 0 to 1.</summary>
        public static float DeadZone { get; set; } = 0.1f;
        public static float RunFrom { get; set; } = 0.5f;

        /// <summary>The same for a controller's stick. It has a least one of its own, which this can only enlarge.</summary>
        public static float ControllerDeadZone { get; set; }

        public static bool JoystickCancelsFollow { get; set; } = true;

        /// <summary>
        /// Where the app's own joystick is, if it has one: its centre in pixels from the top left. It then replaces this one, and
        /// says in <see cref="AppPush"/> how far it is pushed.
        /// </summary>
        public static Vector2? AppJoystick { get; set; }
        public static Vector2 AppPush { get; set; }
    }

    internal sealed class TouchInput
    {
        // How long a finger may rest before it counts as pressed. A second finger arriving sooner turns
        // it into a pinch or a two-finger tap without clicking anything first.
        private const float PressDelay = 0.06f;

        // The list of All Bags scrolls with a finger, so only one that rested this long picks something up
        private const float HoldDelay = 0.4f;

        private readonly struct Finger
        {
            public Finger(int id, Vector2 position, bool lifted)
            {
                Id = id;
                Position = position;
                Lifted = lifted;
            }

            public readonly int Id;
            public readonly Vector2 Position;
            public readonly bool Lifted;
        }

        private readonly UnityInput _mouse;
        private readonly List<Finger> _fingers = new List<Finger>();
        private readonly HashSet<int> _ignored = new HashSet<int>();
        private readonly Queue<Action> _taps = new Queue<Action>();
        private readonly Dictionary<int, Finger> _scripted = new Dictionary<int, Finger>();

        private int? _main, _second, _stick;
        private bool _pressed;
        private float _landedAt;
        private Vector2 _landed;
        private float _pinchFrom, _zoomFrom;
        private ScrollBarBase _scrolled;
        private int _scrolledFrom;
        private bool _caught; // this finger stopped a list that was still moving
        private Vector2 _pressOffset; // from the finger to the Myra control it was meant for
        private MyraTouch.Spot _list;
        private Microsoft.Xna.Framework.Point _listFrom, _outerFrom;
        private bool _looked, _listMoving;
        private bool _nearButton; // in a script's window

        public TouchInput(UnityInput mouse)
        {
            _mouse = mouse;
            UInput.simulateMouseWithTouches = false; // a real mouse still works
        }

        /// <summary>From -1 to 1, up is positive.</summary>
        public Vector2 Stick { get; private set; }

        // At most half an inch, or it would be as big as a hand on a tablet
        public static float StickRadius => Mathf.Min(Mathf.Min(Screen.width, Screen.height) * 0.14f,
            Screen.dpi > 0 ? Screen.dpi * 0.5f : float.MaxValue) * TouchSettings.JoystickSize;

        /// <summary>In pixels from the top left, clear of the notch and rounded corners.</summary>
        public static Vector2 StickCentre
        {
            get
            {
                if (TouchSettings.AppJoystick is { } own)
                    return own;

                Rect safe = Screen.safeArea;
                float room = StickRadius * 1.35f;
                return new Vector2(safe.xMin + room, Screen.height - safe.yMin - room);
            }
        }

        private static bool InWorld => Client.Game?.Scene is GameScene && World.Instance != null && World.Instance.InGame;

        /// <summary>Not under a Myra window or All Bags: those are large, and their own controls may be right there.</summary>
        public static bool StickVisible => InWorld
            && !MyraTouch.IsWindowAt(ToGame(StickCentre)) && !AllBagsGump.IsAt(ToGame(StickCentre));

        /// <summary>For automated tests: a finger that stays down until lifted.</summary>
        public void Script(int id, Vector2 position, bool lifted) => _scripted[id] = new Finger(id, position, lifted);

        /// <summary>Returns false if no finger is involved and there is a mouse to use instead.</summary>
        public bool Send()
        {
            ReadFingers();
            MyraTouch.Prepare(_fingers.Count > 0);
            bool busy = _fingers.Count > 0 || _taps.Count > 0;

            // The press and release of a quick tap, one per frame that is drawn
            if (_taps.Count > 0 && !_mouse.PressUnseen)
                _taps.Dequeue()();

            foreach (Finger finger in _fingers)
            {
                if (finger.Id == _stick) MoveStick(finger);
                else if (finger.Id == _main) MoveMain(finger);
                else if (finger.Id == _second) MoveSecond(finger);
                else if (!_ignored.Contains(finger.Id)) Land(finger);
                else if (finger.Lifted) _ignored.Remove(finger.Id);
            }

            ForgetMissing();

            if (TouchSettings.AppJoystick != null)
                Stick = TouchSettings.AppPush;

            ControllerButtons.Update();
            Walk();
            return busy || !UInput.mousePresent;
        }

        /// <summary>Lets go of everything, when the app goes to the background.</summary>
        public void Cancel()
        {
            BagList.CancelDrag();

            if (_pressed)
                _mouse.SendButton(0, false);

            _pressed = false;
            _main = _second = _stick = null;
            _scrolled = null;
            _list = default;
            _listMoving = false;
            _taps.Clear();
            _ignored.Clear();
            Stick = Vector2.zero;
            ControllerButtons.Update(); // lets go of its buttons too
            Walk();
        }

        private void ReadFingers()
        {
            _fingers.Clear();

            for (int i = 0; i < UInput.touchCount; i++)
            {
                Touch touch = UInput.GetTouch(i);
                _fingers.Add(new Finger(touch.fingerId, new Vector2(touch.position.x, Screen.height - 1 - touch.position.y),
                    touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled));
            }

            _fingers.AddRange(_scripted.Values);

            foreach (Finger finger in _fingers)
            {
                if (finger.Lifted)
                    _scripted.Remove(finger.Id);
            }
        }

        private void Land(Finger finger)
        {
            if (TazUOHost.IsCovered?.Invoke(new Vector2(finger.Position.x, Screen.height - 1 - finger.Position.y)) == true)
            {
                if (!finger.Lifted)
                    _ignored.Add(finger.Id);

                return;
            }

            if (TouchSettings.AppJoystick == null && StickVisible && _stick == null && (finger.Position - StickCentre).magnitude <= StickRadius * 1.25f)
            {
                _stick = finger.Id;
                MoveStick(finger);
            }
            else if (_main == null)
            {
                // The last tap is still being sent; this finger gets its turn next frame
                if (_taps.Count > 0)
                    return;

                _main = finger.Id;
                _pressed = false;
                _scrolled = null;
                _list = default;
                _looked = _listMoving = _nearButton = false;
                _caught = BagList.StopGlide();
                _pressOffset = Vector2.zero;
                _landed = finger.Position;
                _landedAt = UnityEngine.Time.unscaledTime;

                // TazUO only looks again for what is under the pointer when it moves, so a second tap on the very
                // same spot could go to what was there before. Land just beside it and press on it.
                _mouse.MovePointer(finger.Position + Vector2.right * Mathf.Ceil(Client.Game.RenderScale));

                if (finger.Lifted)
                    Lift();
            }
            else if (_second == null && !Client.Game.UO.GameCursor.ItemHold.Enabled)
            {
                _second = finger.Id;
                StartGesture(finger);
            }
            else if (!finger.Lifted)
            {
                _ignored.Add(finger.Id);
            }
        }

        private void MoveMain(Finger finger)
        {
            // A second finger turned this one into half of a gesture
            if (_second != null)
            {
                if (finger.Lifted)
                    EndGesture(_second.Value);

                return;
            }

            if (_pressed)
            {
                _mouse.MovePointer(finger.Position + _pressOffset);

                if (finger.Lifted)
                {
                    Release();
                    _main = null;
                }

                return;
            }

            if (_scrolled != null)
            {
                int reached = _scrolledFrom + (int)((_landed.y - finger.Position.y) / Client.Game.RenderScale);

                if (_scrolled.Parent is BagList bags)
                    bags.Pan(reached, finger.Lifted);
                else
                    _scrolled.Value = reached;

                if (finger.Lifted)
                {
                    _scrolled = null;
                    _main = null;
                }

                return;
            }

            if (_listMoving)
            {
                ScrollList(finger);
                return;
            }

            // A frame after landing, when TazUO knows what is under the pointer. Also for a finger that is already gone: a quick flick
            // can be over by then, and is no tap.
            if (!_looked)
            {
                _looked = true;
                MyraTouch.TryGetScroller(UIManager.MouseOverControl, Input.Mouse.Position, out _list);
                _nearButton = GumpOffset(_landed) != Vector2.zero;
            }

            // Like a menu, a list in a Myra window scrolls with the finger, and only a finger that stayed in place presses
            if (_list.Scroller != null)
            {
                Vector2 dragged = finger.Position - _landed;

                if (dragged.magnitude <= StickRadius * 0.12f)
                {
                    if (finger.Lifted && _list.TapsOnly && (_list.Bar != null || UnityEngine.Time.unscaledTime - _landedAt > HoldDelay))
                        _main = null; // it stopped on the way to scrolling, or reached for the scroll bar
                    else if (finger.Lifted)
                        Lift();

                    return;
                }

                bool upright = Mathf.Abs(dragged.y) > Mathf.Abs(dragged.x);

                if (_list.Edge is { } edge ? upright == (edge == Orientation.Vertical) : !_list.Slider || upright)
                {
                    _listMoving = true;
                    _listFrom = _list.Scroller.ScrollPosition;
                    _outerFrom = _list.Outer?.ScrollPosition ?? default;
                    ScrollList(finger);
                    return;
                }
            }

            if (finger.Lifted)
            {
                Lift();
                return;
            }

            // A menu, and the list of All Bags, scrolls with the finger, and only a finger that stayed in place picks from it
            if (MenuUnderPointer(out ScrollBarBase menu))
            {
                if (menu != null && Mathf.Abs(finger.Position.y - _landed.y) > StickRadius * 0.12f)
                {
                    _scrolled = menu;
                    _scrolledFrom = menu.Value;
                    (menu.Parent?.Parent as ContextMenuShowMenu)?.OpenSubMenu(null); // closes what a tap opened
                }
                else if (UIManager.MouseOverControl is BagList list && UnityEngine.Time.unscaledTime - _landedAt >= HoldDelay && !_mouse.PressUnseen)
                {
                    list.PickUpNext = true;
                    _pressed = true;
                    _pressOffset = Vector2.zero;
                    _mouse.MovePointer(_landed);
                    _mouse.SendButton(0, true);
                }

                return;
            }

            // Pressed where it landed, so that a drag picks up what was under the finger
            bool moved = (finger.Position - _landed).magnitude > StickRadius * 0.08f;

            // Beside a button in a script's window. A tap is meant for the button, but a drag moves the window.
            if (_nearButton && !moved)
                return;

            // On a window's corner or edge. Pressed while it rests, it would also press what is under it, and resizing would select text.
            if (_list.Grip != null && !moved)
                return;

            if ((moved || UnityEngine.Time.unscaledTime - _landedAt >= PressDelay) && !_mouse.PressUnseen)
            {
                _pressed = true;
                _pressOffset = _list.Grip is { } grip ? Offset(_landed, (_, _) => grip) : MyraOffset(_landed);
                _mouse.MovePointer(_landed + _pressOffset);
                _mouse.SendButton(0, true);
            }
        }

        /// <summary>Whether a menu's entry or the list of All Bags was touched, and what scrolls it if it is longer than it shows.</summary>
        private static bool MenuUnderPointer(out ScrollBarBase bar)
        {
            bar = null;
            IGui control = UIManager.MouseOverControl;

            if (control is BagList bags)
            {
                bar = bags.Bar.MaxValue > 0 ? bags.Bar : null;
                return true;
            }

            if (control == null || control is ScrollBarBase || control.RootParent is not ContextMenuShowMenu)
                return false;

            for (; control != null; control = control.Parent)
            {
                if (control is ScrollArea area)
                {
                    bar = area.Children[0] is ScrollBarBase { MaxValue: > 0 } found ? found : null;
                    return true;
                }
            }

            return false;
        }

        private void Release()
        {
            _pressed = false;

            if (_mouse.PressUnseen)
                _taps.Enqueue(() => _mouse.SendButton(0, false));
            else
                _mouse.SendButton(0, false);
        }

        private void Lift()
        {
            _main = null;

            if (_caught && UIManager.MouseOverControl is BagList)
                return;

            Vector2 spot = _landed;

            _taps.Enqueue(() =>
            {
                Vector2 offset = GumpOffset(spot);

                if (offset != Vector2.zero)
                {
                    // TazUO needs a frame to see that the pointer is on another control now
                    _mouse.MovePointer(spot + offset);
                    _taps.Enqueue(() => _mouse.SendButton(0, true));
                }
                else
                {
                    _mouse.MovePointer(spot + MyraOffset(spot));
                    _mouse.SendButton(0, true);
                }

                _taps.Enqueue(() => _mouse.SendButton(0, false));
            });
        }

        private void ScrollList(Finger finger)
        {
            // A list can go away while it is dragged, such as when its window closes
            if (_list.Scroller.Desktop != null)
            {
                Vector2 dragged = (_landed - finger.Position) / Client.Game.RenderScale;
                Microsoft.Xna.Framework.Point wanted = _list.Bar is { } bar
                    ? MyraTouch.DragBar(_list.Scroller, bar, _listFrom, -dragged.x, -dragged.y)
                    : new Microsoft.Xna.Framework.Point(_listFrom.X + (int)dragged.x, _listFrom.Y + (int)dragged.y);
                Microsoft.Xna.Framework.Point reached = MyraTouch.Clamp(_list.Scroller, wanted);
                _list.Scroller.ScrollPosition = reached;

                if (_list.Outer != null)
                    _list.Outer.ScrollPosition = MyraTouch.Clamp(_list.Outer, _outerFrom + (wanted - reached));

                MyraTouch.Scrolled(_list.Scroller);
            }

            if (finger.Lifted)
            {
                _list = default;
                _listMoving = false;
                _main = null;
            }
        }

        /// <summary>How far to move a press so that it lands on the control beside it, in pixels.</summary>
        private Vector2 MyraOffset(Vector2 spot) => Offset(spot, MyraTouch.Snap);

        /// <summary>The same for the windows that scripts make.</summary>
        private Vector2 GumpOffset(Vector2 spot) => Offset(spot, TouchGumps.Snap);

        private Vector2 Offset(Vector2 spot, Func<IGui, Microsoft.Xna.Framework.Point, Microsoft.Xna.Framework.Point> snap)
        {
            Microsoft.Xna.Framework.Point from = ToGame(spot + Vector2.up * _mouse.Lift);
            Microsoft.Xna.Framework.Point to = snap(UIManager.MouseOverControl, from);
            return new Vector2(to.X - from.X, to.Y - from.Y) * Client.Game.RenderScale;
        }

        private static Microsoft.Xna.Framework.Point ToGame(Vector2 pixels) =>
            new Microsoft.Xna.Framework.Point((int)(pixels.x / Client.Game.RenderScale), (int)(pixels.y / Client.Game.RenderScale));

        private void StartGesture(Finger second)
        {
            BagList.CancelDrag();

            if (_pressed)
            {
                _mouse.SendButton(0, false);
                _pressed = false;
            }

            if (!UIManager.IsMouseOverWorld && UIManager.MouseOverControl != null)
            {
                // A right click closes most windows
                _mouse.SendButton(1, true);
                _mouse.SendButton(1, false);
                _pinchFrom = 0;
            }
            else
            {
                _pinchFrom = Client.Game.Scene is GameScene ? (second.Position - PositionOf(_main)).magnitude : 0;
                _zoomFrom = Client.Game.Scene.Camera.Zoom;
            }

            if (second.Lifted)
                EndGesture(_main.Value);
        }

        private void MoveSecond(Finger second)
        {
            if (second.Lifted)
            {
                EndGesture(_main.Value);
                return;
            }

            if (_pinchFrom < 1)
                return;

            float apart = Mathf.Max(1, (second.Position - PositionOf(_main)).magnitude);
            var camera = Client.Game.Scene.Camera;

            // In TazUO's own steps: every new zoom level needs a new image to draw the world on
            float zoom = Mathf.Round(_zoomFrom * _pinchFrom / apart / camera.ZoomStep) * camera.ZoomStep;

            if (Mathf.Abs(zoom - camera.Zoom) > camera.ZoomStep * 0.5f)
                camera.Zoom = zoom;
        }

        // The finger that stays down does nothing more until it is lifted
        private void EndGesture(int remaining)
        {
            _main = _second = null;
            _ignored.Add(remaining);
        }

        private void MoveStick(Finger finger)
        {
            if (finger.Lifted)
            {
                _stick = null;
                Stick = Vector2.zero;
                return;
            }

            Vector2 offset = (finger.Position - StickCentre) / StickRadius;
            Stick = Vector2.ClampMagnitude(new Vector2(offset.x, -offset.y), 1);
        }

        private Vector2 PositionOf(int? id)
        {
            foreach (Finger finger in _fingers)
            {
                if (finger.Id == id)
                    return finger.Position;
            }

            return _landed;
        }

        // Unity can drop a finger without saying it was lifted, such as for a system gesture
        private void ForgetMissing()
        {
            if (IsMissing(_stick))
            {
                _stick = null;
                Stick = Vector2.zero;
            }

            if (IsMissing(_main))
            {
                if (_pressed)
                    Release();

                _listMoving = false;
                _list = default;
                _main = _second = null;
            }

            if (IsMissing(_second))
                _second = null;

            _ignored.RemoveWhere(id => IsMissing(id));
        }

        private bool IsMissing(int? id) => id != null && !_fingers.Exists(f => f.Id == id && !f.Lifted);

        private void Walk()
        {
            GamePad.TouchStick = default;

            // The joystick on the screen goes first. A controller's stick also works while a window covers that one.
            Vector2 push = StickVisible && Stick.magnitude >= TouchSettings.DeadZone ? Stick : ControllerStick.Read();

            if (push == Vector2.zero || !InWorld)
                return;

            Profile profile = ProfileManager.CurrentProfile;

            if (profile.FollowingMode && TouchSettings.JoystickCancelsFollow)
            {
                profile.FollowingMode = false;
                profile.FollowingTarget = 0;
            }

            World.Instance.Player.Pathfinder.StopAutoWalk();

            // TazUO looks at each axis by itself: over 0.3 counts as pushed, over 0.5 as running. Giving it one of
            // eight exact directions makes them all equally wide.
            int eighth = Mathf.RoundToInt(Mathf.Atan2(push.y, push.x) / (Mathf.PI / 4));
            float speed = profile.AlwaysRun || push.magnitude > TouchSettings.RunFrom ? 1f : 0.4f;

            GamePad.TouchStick = new Microsoft.Xna.Framework.Vector2(
                Math.Sign(Mathf.Round(Mathf.Cos(eighth * Mathf.PI / 4) * 2)) * speed,
                Math.Sign(Mathf.Round(Mathf.Sin(eighth * Mathf.PI / 4) * 2)) * speed);
        }
    }
}
