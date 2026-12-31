using System.Collections.Generic;
using ClassicUO;
using PreferenceEnums;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MobileUO.TazUOTests
{
    /// <summary>
    /// MobileUO's button in the top right corner and the list it slides in, for TazUO. It looks like the one in
    /// Scene.unity and shares its rows and saved preferences, but MenuPresenter needs the ClassicUO client.
    /// Lists only what works with TazUO so far.
    /// </summary>
    public sealed class TazUOMenu : MonoBehaviour
    {
        // MobileUO's own names, without Custom: its joystick editor isn't connected yet
        private enum StickSizes { Small, Normal, Large }

        private const float ButtonSize = 32, ListWidth = 110, SlideSeconds = 0.25f;

        private static readonly float[] StickSize = { 0.75f, 1, 1.25f };
        private static readonly float[] DeadZone = { 0.1f, 0.2f, 0.3f };
        private static readonly float[] RunFrom = { 0.5f, 0.7f, 0.9f };

        private readonly List<RaycastResult> _hits = new List<RaycastResult>();
        private Canvas _canvas;
        private RectTransform _edge, _list;
        private GameObject _gameViewRow;
        private Image _button;
        private OptionEnumView _row;
        private Text _header;
        private bool _open;

        public static void Create(Sprite icon, OptionEnumView row, Text header)
        {
            if (EventSystem.current == null)
                new GameObject("Event system", typeof(EventSystem), typeof(StandaloneInputModule));

            var menu = new GameObject("TazUO menu").AddComponent<TazUOMenu>();
            menu._row = row;
            menu._header = header;
            menu.Build(icon);
            menu.Connect();
        }

        private void Build(Sprite icon)
        {
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(640, 400);
            gameObject.AddComponent<GraphicRaycaster>();

            _edge = Child("Right edge", transform);
            _edge.anchorMin = new Vector2(1, 0);
            _edge.anchorMax = _edge.pivot = Vector2.one;
            _edge.sizeDelta = Vector2.zero;

            _list = Child("List", _edge, typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            _list.anchorMin = new Vector2(1, 0);
            _list.anchorMax = Vector2.one;
            _list.pivot = new Vector2(0, 1);
            _list.sizeDelta = new Vector2(ListWidth, -ButtonSize);
            _list.anchoredPosition = new Vector2(0, -ButtonSize);
            _list.GetComponent<Image>().color = new Color(1, 1, 1, 0.47f);

            RectTransform content = Child("Content", _list, typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(0, 1);
            content.sizeDelta = Vector2.zero;
            var layout = content.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(5, 5, 5, 5);
            layout.spacing = 10;
            layout.childControlHeight = layout.childForceExpandHeight = false;
            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scroll = _list.GetComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = _list;
            scroll.horizontal = false;

            AppMenu.Clear();
            Header(content, "Graphics");
            Row(content, typeof(ScaleSizes), UserPreferences.ScaleSize, "View Scale", true);
            _gameViewRow = Row(content, typeof(GameViewSizes), UserPreferences.GameViewSize, "Game View Size", true);

            Header(content, "Input");
            Row(content, typeof(StickSizes), UserPreferences.JoystickSize, "Joystick Size");
            Row(content, typeof(JoystickOpacity), UserPreferences.JoystickOpacity, "Joystick Opacity");
            Row(content, typeof(JoystickDeadZone), UserPreferences.JoystickDeadZone, "Joystick DeadZone");
            Row(content, typeof(JoystickRunThreshold), UserPreferences.JoystickRunThreshold, "Joystick Run Threshold");
            Row(content, typeof(JoystickCancelsFollow), UserPreferences.JoystickCancelsFollow, "Joystick Cancels Follow");

            Header(content, "Developer");
            Row(content, typeof(ShowErrorDetails), UserPreferences.ShowErrorDetails, "Show Error Details");

            RectTransform button = Child("Menu button", _edge, typeof(Image), typeof(Button));
            button.anchorMin = button.anchorMax = button.pivot = Vector2.one;
            button.sizeDelta = Vector2.one * ButtonSize;
            Image image = _button = button.GetComponent<Image>();
            image.sprite = icon;
            image.color = new Color(1, 1, 1, 0.5f);
            button.GetComponent<Button>().onClick.AddListener(() =>
            {
                if (TazUOHost.IsInGame)
                    AppMenu.Open();
                else
                    _open = !_open;
            });
        }

        private void Connect()
        {
            // Found comfortable on an iPad. Until the player picks one, tablets start with it.
            if (TazUOHost.HasRoomAroundGame && !PlayerPrefs.HasKey(nameof(UserPreferences.ScaleSize)))
                UserPreferences.ScaleSize.CurrentValue = (int) ScaleSizes.OneHalf;

            Apply(UserPreferences.ScaleSize, value => TazUOHost.ViewScale = value / 100f);
            Apply(UserPreferences.JoystickSize, value => TouchSettings.JoystickSize = StickSize[Mathf.Clamp(value, 0, 2)]);
            Apply(UserPreferences.JoystickDeadZone, value => TouchSettings.DeadZone = DeadZone[value]);
            Apply(UserPreferences.JoystickRunThreshold, value => TouchSettings.RunFrom = RunFrom[value]);
            Apply(UserPreferences.JoystickCancelsFollow, value => TouchSettings.JoystickCancelsFollow = value != 0);

            // Not at the start: TazUO remembers the size itself, and the player may have dragged the corner since
            UserPreferences.GameViewSize.ValueChanged += value => TazUOHost.ResizeGameView(value / 100f);
            TazUOHost.IsCovered = IsCovered;
            // iOS goes by its own names for kinds of files, and Android by the others
            TazUOHost.PickFile = done => NativeFilePicker.PickFile(path => done(path), "public.text", "public.zip-archive", "text/*", "application/zip");
        }

        private static void Apply(UserPreferences.IntPreference preference, System.Action<int> use)
        {
            preference.ValueChanged += use;
            use(preference.CurrentValue);
        }

        private void Update()
        {
            _open &= !TazUOHost.IsInGame;
            _button.enabled = !AppMenu.IsOpen;

            // Clear of the notch and of rounded corners
            _edge.anchoredPosition = new Vector2((Screen.safeArea.xMax - Screen.width) / _canvas.scaleFactor, 0);

            float target = _open ? -ListWidth : 0;
            float x = Mathf.MoveTowards(_list.anchoredPosition.x, target, ListWidth / SlideSeconds * UnityEngine.Time.unscaledDeltaTime);
            _list.anchoredPosition = new Vector2(x, -ButtonSize);

            // Closed, it would show in the space beside the notch
            _list.gameObject.SetActive(x < 0);
            _gameViewRow.SetActive(TazUOHost.HasRoomAroundGame);
        }

        private bool IsCovered(Vector2 point)
        {
            _hits.Clear();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, _hits);
            return _hits.Count > 0 || MobileOverlay.ConsoleVisible;
        }

        private GameObject Row(Transform parent, System.Type values, UserPreferences.IntPreference preference, string label, bool percentage = false)
        {
            OptionEnumView row = Instantiate(_row, parent);
            row.Initialize(values, preference, label, percentage, percentage);
            AppMenu.AddOption(label, () => row.ValueText, row.UpdateValue, null, preference == UserPreferences.GameViewSize ? () => TazUOHost.HasRoomAroundGame : (System.Func<bool>)null);
            return row.gameObject;
        }

        private void Header(Transform parent, string title)
        {
            Instantiate(_header, parent).text = title;
            AppMenu.AddHeader(title);
        }

        private static RectTransform Child(string name, Transform parent, params System.Type[] parts)
        {
            var child = new GameObject(name, typeof(RectTransform));
            child.transform.SetParent(parent, false);

            foreach (System.Type part in parts)
                child.AddComponent(part);

            return (RectTransform)child.transform;
        }
    }
}
