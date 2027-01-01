using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Mafia.App
{
    /// <summary>Flat dark palette shared by every screen (same tones as the old Android app).</summary>
    public static class Palette
    {
        public static readonly Color Bg = Hex("#1E1E1E");
        public static readonly Color Panel = Hex("#262626");
        public static readonly Color Panel2 = Hex("#333333");
        public static readonly Color Panel3 = Hex("#3D3D3D");
        public static readonly Color Border = Hex("#454545");
        public static readonly Color Text = Hex("#FFFFFF");
        public static readonly Color Muted = Hex("#AAAAAA");
        public static readonly Color Dim = Hex("#7D7D7D");
        public static readonly Color Green = Hex("#4CAF50");
        public static readonly Color GreenLight = Hex("#81C784");
        public static readonly Color GreenDark = Hex("#243826");
        public static readonly Color Gold = Hex("#FFD700");
        public static readonly Color GoldDark = Hex("#3A3418");
        public static readonly Color Orange = Hex("#E65100");
        public static readonly Color Purple = Hex("#6C63FF");
        public static readonly Color PurpleDark = Hex("#2B2640");
        public static readonly Color NightBlue = Hex("#5C6BC0");
        public static readonly Color Blue = Hex("#64B5F6");
        public static readonly Color BlueDark = Hex("#22303F");
        public static readonly Color Crimson = Hex("#EF6C6C");
        public static readonly Color CrimsonDark = Hex("#3A2424");
        public static readonly Color DangerBg = Hex("#C62828");
        public static readonly Color Ink = Hex("#111111");
        public static readonly Color DisabledBg = Hex("#2A2A2A");
        public static readonly Color DisabledText = Hex("#6E6E6E");
        public static readonly Color Overlay = new Color(0f, 0f, 0f, 0.72f);
        public static readonly Color Clear = new Color(0f, 0f, 0f, 0f);

        public static Color Hex(string hex)
        {
            if (!hex.StartsWith("#", StringComparison.Ordinal)) hex = "#" + hex;
            return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.magenta;
        }

        public static Color Alpha(Color c, float a)
        {
            c.a = a;
            return c;
        }
    }

    public enum ButtonStyle
    {
        Primary,
        Secondary,
        Danger,
        Warn,
        Night
    }

    /// <summary>RectTransform helpers using top/left coordinates (pixels at the 1080x1920 reference).</summary>
    public static class RectExt
    {
        public static RectTransform Fill(this RectTransform rt, float left = 0, float bottom = 0, float right = 0, float top = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        public static RectTransform TopLeft(this RectTransform rt, float left, float top, float width, float height)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(left, -top);
            rt.sizeDelta = new Vector2(width, height);
            return rt;
        }

        public static RectTransform TopCenter(this RectTransform rt, float offsetX, float top, float width, float height)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(offsetX, -top);
            rt.sizeDelta = new Vector2(width, height);
            return rt;
        }

        public static RectTransform TopRight(this RectTransform rt, float right, float top, float width, float height)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-right, -top);
            rt.sizeDelta = new Vector2(width, height);
            return rt;
        }

        public static RectTransform Center(this RectTransform rt, float x, float y, float width, float height)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(width, height);
            return rt;
        }

        public static RectTransform BottomLeft(this RectTransform rt, float left, float bottom, float width, float height)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            rt.anchoredPosition = new Vector2(left, bottom);
            rt.sizeDelta = new Vector2(width, height);
            return rt;
        }

        public static RectTransform BottomCenter(this RectTransform rt, float offsetX, float bottom, float width, float height)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(offsetX, bottom);
            rt.sizeDelta = new Vector2(width, height);
            return rt;
        }

        public static RectTransform BottomRight(this RectTransform rt, float right, float bottom, float width, float height)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-right, bottom);
            rt.sizeDelta = new Vector2(width, height);
            return rt;
        }

        public static RectTransform StretchTop(this RectTransform rt, float left, float right, float top, float height)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(left, -top - height);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        public static RectTransform StretchBottom(this RectTransform rt, float left, float right, float bottom, float height)
        {
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, bottom + height);
            return rt;
        }

        public static RectTransform StretchBetween(this RectTransform rt, float left, float right, float top, float bottom)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }
    }

    /// <summary>Builds all uGUI elements in code so scenes stay tiny and merge-friendly.</summary>
    public static class UiKit
    {
        private static bool _initialized;

        public static Font DisplayFont { get; private set; }
        public static Font RegularFont { get; private set; }
        public static Font MediumFont { get; private set; }
        public static Font SemiBoldFont { get; private set; }
        public static Font BoldFont { get; private set; }

        public static Sprite Rounded { get; private set; }
        public static Sprite RoundedSmall { get; private set; }

        public static void Init()
        {
            if (_initialized) return;
            _initialized = true;

            RegularFont = Resources.Load<Font>("Fonts/Barlow-Regular");
            MediumFont = Resources.Load<Font>("Fonts/Barlow-Medium");
            SemiBoldFont = Resources.Load<Font>("Fonts/Barlow-SemiBold");
            BoldFont = Resources.Load<Font>("Fonts/Barlow-Bold");
            // One bold sans everywhere, like the old Android app.
            DisplayFont = BoldFont;

            Font fallback = null;
            try { fallback = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
            if (fallback == null)
            {
                try { fallback = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { }
            }
            if (BoldFont == null) BoldFont = fallback;
            if (DisplayFont == null) DisplayFont = BoldFont;
            if (RegularFont == null) RegularFont = fallback;
            if (MediumFont == null) MediumFont = fallback;
            if (SemiBoldFont == null) SemiBoldFont = fallback;

            // Slightly rounded rectangles, close to stock Android corners.
            Rounded = MakeRoundedSprite(48, 10f, 12);
            RoundedSmall = MakeRoundedSprite(40, 8f, 10);
        }

        // ------------------------------------------------------------------
        // Procedural sprites (no art assets required)
        // ------------------------------------------------------------------

        private static Sprite MakeRoundedSprite(int size, float radius, int border)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = Mathf.Abs(x + 0.5f - half);
                    float py = Mathf.Abs(y + 0.5f - half);
                    float qx = px - (half - radius);
                    float qy = py - (half - radius);
                    float ox = Mathf.Max(qx, 0f);
                    float oy = Mathf.Max(qy, 0f);
                    float outside = Mathf.Sqrt(ox * ox + oy * oy);
                    float inside = Mathf.Min(Mathf.Max(qx, qy), 0f);
                    float dist = outside + inside - radius;
                    float alpha = Mathf.Clamp01(0.5f - dist);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        }

        // ------------------------------------------------------------------
        // Element factories
        // ------------------------------------------------------------------

        public static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.localScale = Vector3.one;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = Vector2.zero;
            return rt;
        }

        public static Image NewImage(Transform parent, string name, Color color, Sprite sprite = null, bool raycast = false)
        {
            RectTransform rt = NewRect(name, parent);
            var image = rt.gameObject.AddComponent<Image>();
            image.color = color;
            image.sprite = sprite;
            image.raycastTarget = raycast;
            if (sprite != null && sprite.border.sqrMagnitude > 0f) image.type = Image.Type.Sliced;
            return image;
        }

        public static Image NewRounded(Transform parent, string name, Color color, bool raycast = false)
        {
            return NewImage(parent, name, color, Rounded, raycast);
        }

        public static Image NewSmallRounded(Transform parent, string name, Color color, bool raycast = false)
        {
            return NewImage(parent, name, color, RoundedSmall, raycast);
        }

        public static Text NewText(Transform parent, string name, string content, float fontSize, Color color, Font font = null, TextAnchor anchor = TextAnchor.MiddleLeft, bool wrap = false)
        {
            RectTransform rt = NewRect(name, parent);
            var text = rt.gameObject.AddComponent<Text>();
            text.font = font ?? RegularFont;
            text.fontSize = Mathf.RoundToInt(fontSize);
            text.color = color;
            text.alignment = anchor;
            text.text = content ?? string.Empty;
            text.raycastTarget = false;
            text.supportRichText = true;
            text.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.lineSpacing = 1.05f;
            return text;
        }

        public static InputField NewInput(Transform parent, string name, string placeholder, int characterLimit, Color background)
        {
            RectTransform rt = NewRect(name, parent);
            var bg = rt.gameObject.AddComponent<Image>();
            bg.sprite = Rounded;
            bg.type = Image.Type.Sliced;
            bg.color = background;
            bg.raycastTarget = true;

            var input = rt.gameObject.AddComponent<InputField>();

            Text text = NewText(rt, "Text", string.Empty, 44f, Palette.Text, MediumFont, TextAnchor.MiddleLeft);
            text.rectTransform.Fill(28, 6, 28, 6);
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Truncate;

            Text ph = NewText(rt, "Placeholder", placeholder, 42f, Palette.Muted, RegularFont, TextAnchor.MiddleLeft);
            ph.rectTransform.Fill(28, 6, 28, 6);
            ph.horizontalOverflow = HorizontalWrapMode.Overflow;
            ph.verticalOverflow = VerticalWrapMode.Truncate;

            input.textComponent = text;
            input.placeholder = ph;
            input.targetGraphic = bg;
            input.characterLimit = characterLimit;
            input.lineType = InputField.LineType.SingleLine;
            input.contentType = InputField.ContentType.Standard;
            input.customCaretColor = true;
            input.caretColor = Palette.GreenLight;
            input.caretWidth = 3;
            input.selectionColor = Palette.Alpha(Palette.Green, 0.35f);
            input.transition = Selectable.Transition.ColorTint;
            input.colors = TintBlock(1f, 0.94f, 0.86f, 0.75f);
            return input;
        }

        public static ColorBlock TintBlock(float normal, float highlighted, float pressed, float disabled)
        {
            return new ColorBlock
            {
                normalColor = new Color(normal, normal, normal, 1f),
                highlightedColor = new Color(highlighted, highlighted, highlighted, 1f),
                pressedColor = new Color(pressed, pressed, pressed, 1f),
                selectedColor = new Color(normal, normal, normal, 1f),
                disabledColor = new Color(disabled, disabled, disabled, 1f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };
        }

        public static UiButton NewButton(Transform parent, string name, string label, ButtonStyle style, Action onClick, float fontSize = 40f, Font font = null, TextAnchor align = TextAnchor.MiddleCenter, float horizontalPadding = 18f)
        {
            GetStyleColors(style, out Color bg, out Color fg);
            Image background = NewRounded(parent, name, bg, true);
            var button = background.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = TintBlock(1f, 0.93f, 0.82f, 1f);
            button.navigation = new Navigation { mode = Navigation.Mode.None };

            Text text = NewText(background.transform, "Label", label, fontSize, fg, font ?? BoldFont, align);
            text.rectTransform.Fill(horizontalPadding, 2, horizontalPadding, 2);
            text.resizeTextForBestFit = false;

            var ui = background.gameObject.AddComponent<UiButton>();
            ui.Init(button, background, text, bg, fg, onClick);
            return ui;
        }

        public static void GetStyleColors(ButtonStyle style, out Color background, out Color foreground)
        {
            switch (style)
            {
                case ButtonStyle.Primary:
                    background = Palette.Green; foreground = Palette.Text; break;
                case ButtonStyle.Danger:
                    background = Palette.DangerBg; foreground = Palette.Text; break;
                case ButtonStyle.Warn:
                    background = Palette.Orange; foreground = Palette.Text; break;
                case ButtonStyle.Night:
                    background = Palette.NightBlue; foreground = Palette.Text; break;
                case ButtonStyle.Secondary:
                default:
                    background = Palette.Panel3; foreground = Palette.Text; break;
            }
        }

        public static ScrollRect NewScroll(Transform parent, string name, out RectTransform content, float spacing = 14f, RectOffset padding = null)
        {
            RectTransform rt = NewRect(name, parent);
            var scroll = rt.gameObject.AddComponent<ScrollRect>();
            var hitArea = rt.gameObject.AddComponent<Image>();
            hitArea.color = Palette.Clear;
            hitArea.raycastTarget = true;

            RectTransform viewport = NewRect("Viewport", rt);
            viewport.Fill();
            viewport.gameObject.AddComponent<RectMask2D>();

            content = NewRect("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;

            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.padding = padding ?? new RectOffset(0, 0, 0, 0);
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.elasticity = 0.08f;
            scroll.inertia = true;
            scroll.decelerationRate = 0.135f;
            scroll.scrollSensitivity = 42f;
            return scroll;
        }

        /// <summary>Creates a plain flat row for a VerticalLayoutGroup list.</summary>
        public static Image NewListRow(Transform content, string name, float height, Color? color = null, float radius = 10f, bool raycast = false)
        {
            Image bg = NewRounded(content, name, color ?? Palette.Panel2, raycast);
            var le = bg.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            le.flexibleWidth = 1f;
            return bg;
        }

        public static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                GameObject child = parent.GetChild(i).gameObject;
                child.SetActive(false);
                UnityEngine.Object.Destroy(child);
            }
        }
    }

    /// <summary>Wrapper around a uGUI Button with predictable colours and label handling.</summary>
    public sealed class UiButton : MonoBehaviour
    {
        public Button Button { get; private set; }
        public Image Background { get; private set; }
        public Text Label { get; private set; }
        public RectTransform Rect { get; private set; }

        private Color _normalBackground;
        private Color _normalForeground;
        private Action _onClick;
        private bool _interactable = true;

        public bool Interactable => _interactable;

        public void Init(Button button, Image background, Text label, Color normalBackground, Color normalForeground, Action onClick)
        {
            Button = button;
            Background = background;
            Label = label;
            Rect = (RectTransform)transform;
            _normalBackground = normalBackground;
            _normalForeground = normalForeground;
            _onClick = onClick;
            button.onClick.AddListener(HandleClick);
        }

        private void HandleClick()
        {
            if (_interactable) _onClick?.Invoke();
        }

        public void SetInteractable(bool value)
        {
            _interactable = value;
            if (Button != null) Button.interactable = value;
            if (Background != null) Background.color = value ? _normalBackground : Palette.DisabledBg;
            if (Label != null) Label.color = value ? _normalForeground : Palette.DisabledText;
        }

        public void SetLabel(string text)
        {
            if (Label != null) Label.text = text;
        }

        public void SetColors(Color background, Color foreground)
        {
            _normalBackground = background;
            _normalForeground = foreground;
            SetInteractable(_interactable);
        }

        public void SetActive(bool active)
        {
            if (gameObject.activeSelf != active) gameObject.SetActive(active);
        }
    }

    /// <summary>Keeps a full-screen view inside the device's safe area (notches, rounded corners).</summary>
    public sealed class SafeAreaFitter : MonoBehaviour
    {
        private Rect _lastSafeArea;
        private int _lastWidth;
        private int _lastHeight;

        private void OnEnable()
        {
            Apply();
        }

        private void Update()
        {
            if (_lastWidth != Screen.width || _lastHeight != Screen.height || _lastSafeArea != Screen.safeArea)
            {
                Apply();
            }
        }

        private void Apply()
        {
            int w = Screen.width;
            int h = Screen.height;
            Rect safe = Screen.safeArea;
            _lastWidth = w;
            _lastHeight = h;
            _lastSafeArea = safe;
            if (w <= 0 || h <= 0) return;

            var rt = (RectTransform)transform;
            rt.anchorMin = new Vector2(safe.xMin / w, safe.yMin / h);
            rt.anchorMax = new Vector2(safe.xMax / w, safe.yMax / h);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }
}
