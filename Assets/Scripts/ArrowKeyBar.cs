using MobileUO;
using PreferenceEnums;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Four arrow keys right above the on-screen keyboard, which has none. They move the cursor in the text being typed.
/// The buttons for Esc, Ctrl, Alt and Shift join them there, because the keyboard would cover their usual corner.
/// </summary>
public class ArrowKeyBar : MonoBehaviour
{
    // In inches, so they are as large for a finger on a phone as on a tablet
    private const float KeyWidth = 0.36f, KeyHeight = 0.24f, Gap = 0.03f;
    private const float UsualDpi = 160;

    // Right after a letter, an iPhone gives touches up to 24 points above the keyboard to its top row, and types another.
    // An iPad has its own buttons there, and doesn't.
    private const float KeyboardReach = 0.2f;

    private RectTransform bar;
    private RectTransform modifierKeys;
    private bool modifierKeysMoved;

    /// <param name="modifierKeys">Fixed to the bottom right corner of a canvas, and only active while the player wants them.</param>
    public static void Create(RectTransform modifierKeys)
    {
        var canvas = new GameObject("Arrow keys", typeof(Canvas), typeof(GraphicRaycaster), typeof(ArrowKeyBar)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -1; // under the menu
        canvas.GetComponent<ArrowKeyBar>().modifierKeys = modifierKeys;
    }

    private void Awake()
    {
        bar = new GameObject("Bar", typeof(RectTransform)).GetComponent<RectTransform>();
        bar.SetParent(transform, false);
        bar.anchorMin = bar.anchorMax = Vector2.zero;
        bar.pivot = new Vector2(1, 0);

        AddKey(0, Vector2Int.left);
        AddKey(1, Vector2Int.up);
        AddKey(2, Vector2Int.down);
        AddKey(3, Vector2Int.right);
        bar.gameObject.SetActive(false);
    }

    private void AddKey(int place, Vector2Int direction)
    {
        var key = new GameObject("Arrow", typeof(RectTransform), typeof(ArrowKey)).GetComponent<ArrowKey>();
        key.transform.SetParent(bar, false);
        key.Direction = direction;
        var rect = key.rectTransform;
        rect.anchorMin = new Vector2(place / 4f, 0);
        rect.anchorMax = new Vector2((place + 1) / 4f, 1);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private void LateUpdate()
    {
        var arrows = TazUOClient.IsRunning && UserPreferences.ShowArrowKeys.CurrentValue == (int) ShowArrowKeys.On;
        var modifiers = TazUOClient.IsRunning && modifierKeys != null && modifierKeys.gameObject.activeInHierarchy;
        var wanted = arrows || modifiers;
        var top = wanted ? TazUOClient.KeyboardTop : null;
        var inch = Screen.dpi > 0 ? Screen.dpi : UsualDpi;
        var size = new Vector2(4 * (KeyWidth + Gap), KeyHeight + Gap) * inch;
        var reach = Application.platform == RuntimePlatform.IPhonePlayer && !TazUOClient.HasRoomAroundGame ? KeyboardReach * inch : 0;
        TazUOClient.BarOverKeyboard = wanted ? reach + size.y : 0;

        var showBar = arrows && top.HasValue;
        if (bar.gameObject.activeSelf != showBar)
        {
            bar.gameObject.SetActive(showBar);
        }

        var right = Screen.safeArea.xMax;
        if (showBar)
        {
            bar.sizeDelta = size;
            bar.anchoredPosition = new Vector2(right, top.Value + reach);
            right -= size.x;
        }

        if (modifiers && top.HasValue)
        {
            MoveModifierKeys(new Vector2(right, top.Value + reach + Gap * inch / 2), KeyHeight * inch);
        }
        else if (modifierKeysMoved)
        {
            modifierKeysMoved = false;
            modifierKeys.localScale = Vector3.one;
            modifierKeys.anchoredPosition = Vector2.zero;
        }
    }

    // The buttons themselves move, so one that is held down stays so
    private void MoveModifierKeys(Vector2 corner, float height)
    {
        modifierKeysMoved = true;
        var canvas = modifierKeys.GetComponentInParent<Canvas>().scaleFactor;
        var key = (RectTransform) modifierKeys.GetChild(0);
        var scale = height / (key.rect.height * canvas);
        // As high as the arrows, unless the screen is too narrow for that
        scale = Mathf.Min(scale, (corner.x - Screen.safeArea.xMin) / (modifierKeys.rect.width * canvas));
        modifierKeys.localScale = new Vector3(scale, scale, 1);
        modifierKeys.position = corner;
    }

    private void OnDestroy()
    {
        TazUOClient.BarOverKeyboard = 0;
    }

    /// <summary>Draws its own arrow, because not every font has them. The gap around it belongs to the key too.</summary>
    private class ArrowKey : MaskableGraphic, IPointerDownHandler, IPointerUpHandler
    {
        private const float RepeatDelay = 0.4f, RepeatInterval = 0.06f;

        private static readonly Color32 Back = new Color32(80, 80, 85, 240), Pressed = new Color32(135, 135, 140, 250), Arrow = new Color32(255, 255, 255, 255);

        public Vector2Int Direction;
        private bool held;
        private float repeatAt;

        public void OnPointerDown(PointerEventData eventData)
        {
            Hold(true);
            repeatAt = Time.unscaledTime + RepeatDelay;
            Press();
        }

        public void OnPointerUp(PointerEventData eventData) => Hold(false);

        protected override void OnDisable()
        {
            held = false;
            base.OnDisable();
        }

        private void Update()
        {
            if (held && Time.unscaledTime >= repeatAt)
            {
                repeatAt = Time.unscaledTime + RepeatInterval;
                Press();
            }
        }

        private void Press() => TazUOClient.MoveTextCursor(Direction.x, -Direction.y);

        private void Hold(bool value)
        {
            held = value;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = GetPixelAdjustedRect();
            var gap = rect.height * Gap / (KeyHeight + Gap) / 2;
            Color32 back = held ? Pressed : Back;
            mesh.AddVert(new Vector3(rect.xMin + gap, rect.yMin + gap), back, Vector2.zero);
            mesh.AddVert(new Vector3(rect.xMin + gap, rect.yMax - gap), back, Vector2.zero);
            mesh.AddVert(new Vector3(rect.xMax - gap, rect.yMax - gap), back, Vector2.zero);
            mesh.AddVert(new Vector3(rect.xMax - gap, rect.yMin + gap), back, Vector2.zero);
            mesh.AddTriangle(0, 1, 2);
            mesh.AddTriangle(2, 3, 0);

            Vector2 forward = (Vector2) Direction * (rect.height * 0.2f), side = new Vector2(-forward.y, forward.x) * 1.2f;
            mesh.AddVert(rect.center + forward, Arrow, Vector2.zero);
            mesh.AddVert(rect.center - forward + side, Arrow, Vector2.zero);
            mesh.AddVert(rect.center - forward - side, Arrow, Vector2.zero);
            mesh.AddTriangle(4, 5, 6);
        }
    }
}
