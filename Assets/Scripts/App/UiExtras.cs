using System;
using UnityEngine;
using UnityEngine.UI;

namespace Mafia.App
{
    /// <summary>
    /// Keeps a vertically stretched column centred and at most <see cref="maxWidth"/>
    /// reference pixels wide. On tall phones the column uses the full width; on wide
    /// desktop/tablet windows it stays phone-shaped in the middle of the screen.
    /// </summary>
    public sealed class MaxWidthFitter : MonoBehaviour
    {
        public float maxWidth = 1080f;

        private RectTransform _rt;
        private RectTransform _parent;
        private float _lastParentWidth = -1f;

        private void Awake()
        {
            Cache();
        }

        private void OnEnable()
        {
            Cache();
            Apply();
        }

        private void LateUpdate()
        {
            if (_parent == null) Cache();
            if (_parent == null) return;
            float parentWidth = _parent.rect.width;
            if (Mathf.Abs(parentWidth - _lastParentWidth) > 0.01f) Apply();
        }

        private void Cache()
        {
            if (_rt == null) _rt = (RectTransform)transform;
            if (_parent == null) _parent = transform.parent as RectTransform;
        }

        private void Apply()
        {
            if (_parent == null) return;
            _lastParentWidth = _parent.rect.width;
            float width = Mathf.Max(0f, Mathf.Min(_lastParentWidth, maxWidth));
            _rt.anchorMin = new Vector2(0.5f, 0f);
            _rt.anchorMax = new Vector2(0.5f, 1f);
            _rt.pivot = new Vector2(0.5f, 0.5f);
            _rt.sizeDelta = new Vector2(width, 0f);
            _rt.anchoredPosition = Vector2.zero;
        }
    }

    /// <summary>Small layout/colour helpers shared by the views.</summary>
    public static class UiFx
    {
        public static Color ToneColor(string tone)
        {
            switch (tone)
            {
                case "night": return Palette.Blue;
                case "death": return Palette.Crimson;
                case "vote": return Palette.Gold;
                case "win": return Palette.Gold;
                case "system": return Palette.Dim;
                case "info": return Palette.Muted;
                case "day":
                default: return Palette.Text;
            }
        }

        /// <summary>Makes a layout row clickable with a subtle tint on hover/press.</summary>
        public static Button MakeRowClickable(Image row, Action onClick)
        {
            if (row == null) return null;
            var button = row.gameObject.AddComponent<Button>();
            button.targetGraphic = row;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = UiKit.TintBlock(1f, 0.94f, 0.84f, 1f);
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            if (onClick != null) button.onClick.AddListener(() => onClick());
            return button;
        }

        /// <summary>Scroll view whose rows are auto-height children (used for wrapped text feeds).</summary>
        public static ScrollRect NewAutoScroll(Transform parent, string name, out RectTransform content, float spacing, RectOffset padding)
        {
            RectTransform rt = UiKit.NewRect(name, parent);
            var scroll = rt.gameObject.AddComponent<ScrollRect>();
            var hitArea = rt.gameObject.AddComponent<Image>();
            hitArea.color = Palette.Clear;
            hitArea.raycastTarget = true;

            RectTransform viewport = UiKit.NewRect("Viewport", rt);
            viewport.Fill();
            viewport.gameObject.AddComponent<RectMask2D>();

            content = UiKit.NewRect("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;

            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.padding = padding ?? new RectOffset(0, 0, 0, 0);
            layout.childAlignment = TextAnchor.UpperLeft;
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
            scroll.scrollSensitivity = 36f;
            return scroll;
        }

        public static void Resize(RectTransform rt, float width, float height)
        {
            if (rt == null) return;
            rt.sizeDelta = new Vector2(width, height);
        }
    }
}
