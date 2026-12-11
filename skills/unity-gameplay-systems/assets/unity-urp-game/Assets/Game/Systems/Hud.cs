using System;
using Game.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.OnScreen;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Game.Systems
{
    /// <summary>
    /// The HUD, built in code with uGUI. It shows state and never owns rules:
    /// the game pushes values in, and text is rebuilt only when a value changes.
    /// The built-in font keeps the starter asset-free; move to TextMeshPro when
    /// the game gets its own typeface.
    /// </summary>
    public sealed class Hud : IDisposable
    {
        // The HUD is laid out for these sizes and scaled to the screen. A portrait
        // screen gets its own, smaller reference so text stays readable on a phone.
        static readonly Vector2 k_LandscapeReference = new Vector2(1280f, 720f);
        static readonly Vector2 k_PortraitReference = new Vector2(540f, 960f);
        const float k_FlashDuration = 0.22f;

        readonly GameObject m_Root;
        readonly Canvas m_Canvas;
        readonly CanvasScaler m_Scaler;
        readonly Sprite m_Disc;
        readonly RectTransform m_SafeArea;
        readonly Text m_Score;
        readonly Text m_Timer;
        readonly Text m_Status;
        readonly RectTransform m_StatusRect;
        readonly Image m_StatusAccent;
        readonly GameObject m_TouchControls;
        readonly Color m_AccentColor = Colors.Hex("#f5ba49");
        readonly Color m_FlashColor = Colors.Hex("#48baa7");

        Rect m_AppliedSafeArea;
        Vector2Int m_AppliedScreen;
        int m_ShownScore = -1;
        int m_ShownTarget = -1;
        int m_ShownSeconds = -1;
        bool m_ShownComplete;
        bool m_HasShownStatus;
        float m_FlashRemaining;
        bool m_ReducedMotion;

        public Hud(Transform parent)
        {
            m_Root = new GameObject("HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            m_Root.transform.SetParent(parent, false);
            m_Canvas = m_Root.GetComponent<Canvas>();
            m_Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            m_Canvas.sortingOrder = 10;
            m_Scaler = m_Root.GetComponent<CanvasScaler>();
            m_Scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            m_Scaler.referenceResolution = k_LandscapeReference;
            m_Scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            m_Scaler.matchWidthOrHeight = 0.5f;
            m_Disc = BuildDisc();

            m_SafeArea = Rect("Safe Area", m_Root.transform);
            Stretch(m_SafeArea);

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Color panel = Colors.Hex("#151713", 0.78f);
            Color label = Colors.Hex("#b9b4a2");
            Color value = Colors.Hex("#f6f1df");

            RectTransform score = Panel("Score", m_SafeArea, panel, new Vector2(0f, 1f), new Vector2(24f, -24f), new Vector2(210f, 76f));
            Label("Label", score, font, "RELAYS", 15, label, TextAnchor.UpperLeft, new Vector2(14f, -8f));
            m_Score = Label("Value", score, font, "0 / 0", 32, value, TextAnchor.LowerLeft, new Vector2(14f, 8f));

            RectTransform timer = Panel("Timer", m_SafeArea, panel, new Vector2(1f, 1f), new Vector2(-24f, -24f), new Vector2(150f, 76f));
            Label("Label", timer, font, "TIME", 15, label, TextAnchor.UpperLeft, new Vector2(14f, -8f));
            m_Timer = Label("Value", timer, font, "00:00", 32, value, TextAnchor.LowerLeft, new Vector2(14f, 8f));

            m_StatusRect = Panel("Status", m_SafeArea, panel, new Vector2(0.5f, 0f), new Vector2(0f, 28f), new Vector2(320f, 46f));
            m_Status = Label("Text", m_StatusRect, font, string.Empty, 22, value, TextAnchor.MiddleCenter, Vector2.zero);
            RectTransform accent = Rect("Accent", m_StatusRect);
            accent.anchorMin = new Vector2(0f, 0f);
            accent.anchorMax = new Vector2(0f, 1f);
            accent.pivot = new Vector2(0f, 0.5f);
            accent.sizeDelta = new Vector2(4f, 0f);
            m_StatusAccent = accent.gameObject.AddComponent<Image>();
            m_StatusAccent.color = m_AccentColor;
            m_StatusAccent.raycastTarget = false;

            m_TouchControls = BuildTouchControls(m_SafeArea, font, m_Disc);
            SetTouchControlsVisible(false);
            ApplySafeArea();
        }

        public bool TouchControlsVisible => m_TouchControls.activeSelf;

        public void SetTouchControlsVisible(bool visible)
        {
            if (m_TouchControls.activeSelf != visible) m_TouchControls.SetActive(visible);
            // Keep the status line clear of the stick and button.
            m_StatusRect.anchoredPosition = new Vector2(0f, visible ? 216f : 28f);
        }

        public void SetReducedMotion(bool enabled)
        {
            m_ReducedMotion = enabled;
            if (enabled) EndFlash();
        }

        public void FlashPickup()
        {
            if (m_ReducedMotion) return;
            m_FlashRemaining = k_FlashDuration;
        }

        /// <param name="unscaledDeltaTime">UI motion keeps running while gameplay time is slowed or stopped.</param>
        public void Update(int score, int target, float elapsed, bool complete, float unscaledDeltaTime)
        {
            if (Screen.safeArea != m_AppliedSafeArea || Screen.width != m_AppliedScreen.x || Screen.height != m_AppliedScreen.y)
                ApplySafeArea();
            // The canvas knows the size it is drawn at, which is not always the screen's (a capture, a split view).
            Rect pixels = m_Canvas.pixelRect;
            Vector2 reference = pixels.height > pixels.width ? k_PortraitReference : k_LandscapeReference;
            if (m_Scaler.referenceResolution != reference) m_Scaler.referenceResolution = reference;

            if (score != m_ShownScore || target != m_ShownTarget)
            {
                m_ShownScore = score;
                m_ShownTarget = target;
                m_Score.text = score + " / " + target;
            }

            int seconds = Mathf.FloorToInt(elapsed);
            if (seconds != m_ShownSeconds)
            {
                m_ShownSeconds = seconds;
                m_Timer.text = (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00");
            }

            if (complete != m_ShownComplete || !m_HasShownStatus)
            {
                m_ShownComplete = complete;
                m_HasShownStatus = true;
                m_Status.text = complete ? "Relay grid online" : "Collect relays";
            }

            if (m_FlashRemaining > 0f)
            {
                m_FlashRemaining -= unscaledDeltaTime;
                if (m_FlashRemaining <= 0f)
                {
                    EndFlash();
                }
                else
                {
                    float t = 1f - m_FlashRemaining / k_FlashDuration;
                    float punch = Mathf.Sin(t * Mathf.PI);
                    m_StatusRect.localScale = Vector3.one * (1f + 0.06f * punch);
                    m_StatusAccent.color = Color.Lerp(m_AccentColor, m_FlashColor, punch);
                }
            }
        }

        void EndFlash()
        {
            m_FlashRemaining = 0f;
            m_StatusRect.localScale = Vector3.one;
            m_StatusAccent.color = m_AccentColor;
        }

        // Keeps every HUD element inside the notch, rounded corners and home indicator.
        void ApplySafeArea()
        {
            m_AppliedSafeArea = Screen.safeArea;
            m_AppliedScreen = new Vector2Int(Screen.width, Screen.height);
            if (Screen.width <= 0 || Screen.height <= 0) return;
            Rect safe = m_AppliedSafeArea;
            m_SafeArea.anchorMin = new Vector2(safe.xMin / Screen.width, safe.yMin / Screen.height);
            m_SafeArea.anchorMax = new Vector2(safe.xMax / Screen.width, safe.yMax / Screen.height);
        }

        // An on-screen stick and button. They drive a virtual gamepad, so GameInput
        // reads them through the same actions as a real one.
        static GameObject BuildTouchControls(RectTransform parent, Font font, Sprite disc)
        {
            if (EventSystem.current == null)
            {
                var eventSystem = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                eventSystem.transform.SetParent(parent.root, false);
                eventSystem.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            }

            RectTransform root = Rect("Touch Controls", parent);
            Stretch(root);
            // Built inactive: an on-screen control binds its control path when it is enabled.
            root.gameObject.SetActive(false);

            RectTransform stickBase = Panel("Stick", root, Colors.Hex("#f6f1df", 0.16f), new Vector2(0f, 0f), new Vector2(28f, 28f), new Vector2(168f, 168f));
            stickBase.GetComponent<Image>().sprite = disc;
            RectTransform knob = Rect("Knob", stickBase);
            knob.sizeDelta = new Vector2(76f, 76f);
            var knobImage = knob.gameObject.AddComponent<Image>();
            knobImage.sprite = disc;
            knobImage.color = Colors.Hex("#f5ba49", 0.9f);
            var stick = knob.gameObject.AddComponent<OnScreenStick>();
            stick.movementRange = 52f;
            stick.controlPath = "<Gamepad>/leftStick";

            RectTransform dash = Panel("Dash", root, Colors.Hex("#48baa7", 0.85f), new Vector2(1f, 0f), new Vector2(-28f, 46f), new Vector2(124f, 124f));
            dash.GetComponent<Image>().sprite = disc;
            dash.GetComponent<Image>().raycastTarget = true;
            Label("Text", dash, font, "DASH", 22, Colors.Hex("#151713"), TextAnchor.MiddleCenter, Vector2.zero);
            var button = dash.gameObject.AddComponent<OnScreenButton>();
            button.controlPath = "<Gamepad>/buttonSouth";

            return root.gameObject;
        }

        // A white anti-aliased disc, tinted per image. Enough for round controls without an art asset.
        static Sprite BuildDisc()
        {
            const int size = 128;
            var pixels = new Color32[size * size];
            float radius = size * 0.5f - 1f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size * 0.5f, size * 0.5f));
                    byte alpha = (byte)(Mathf.Clamp01(radius - distance + 0.5f) * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                }
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "HUD Disc", wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        /// <summary>A solid panel anchored and pivoted at one corner or edge of its parent.</summary>
        static RectTransform Panel(string name, Transform parent, Color color, Vector2 anchor, Vector2 position, Vector2 size)
        {
            RectTransform rect = Rect(name, parent);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return rect;
        }

        static Text Label(string name, RectTransform parent, Font font, string content, int size, Color color, TextAnchor anchor, Vector2 inset)
        {
            RectTransform rect = Rect(name, parent);
            Stretch(rect);
            rect.offsetMin = new Vector2(Mathf.Abs(inset.x), Mathf.Max(0f, inset.y));
            rect.offsetMax = new Vector2(-Mathf.Abs(inset.x), Mathf.Min(0f, inset.y));
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.alignment = anchor;
            text.text = content;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(m_Disc.texture);
            UnityEngine.Object.Destroy(m_Disc);
            UnityEngine.Object.Destroy(m_Root);
        }
    }
}
