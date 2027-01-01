using Mafia.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Mafia.App
{
    /// <summary>
    /// Flat panel showing the town feed, newest entry first. Rebuilds only when
    /// entries change so selection clicks stay cheap.
    /// </summary>
    public sealed class FeedCard
    {
        private const int MaxEntries = 60;

        public RectTransform Root { get; }
        private readonly ScrollRect _scroll;
        private readonly RectTransform _content;
        private int _signature;

        public FeedCard(Transform parent, string name = "FeedCard")
        {
            Root = UiKit.NewRounded(parent, name, Palette.Panel, false).rectTransform;
            Text title = UiKit.NewText(Root, "Title", "Town feed", 34f, Palette.Muted, UiKit.SemiBoldFont, TextAnchor.MiddleLeft);
            title.rectTransform.TopLeft(24, 12, 300, 44);

            _scroll = UiFx.NewAutoScroll(Root, "FeedScroll", out _content, 8f, new RectOffset(24, 24, 4, 18));
            _scroll.GetComponent<RectTransform>().StretchBetween(0, 0, 54, 0);
        }

        public void Set(GameSnapshot snap)
        {
            GameFeedView[] feed = snap.feed ?? new GameFeedView[0];
            int signature = feed.Length == 0 ? 0 : (feed[0].id * 397) ^ (feed[feed.Length - 1].id * 31) ^ (feed.Length * 17);
            if (signature == _signature) return;
            _signature = signature;

            UiKit.ClearChildren(_content);
            int shown = 0;
            for (int i = feed.Length - 1; i >= 0 && shown < MaxEntries; i--, shown++)
            {
                GameFeedView entry = feed[i];
                bool emphasis = entry.tone == "death" || entry.tone == "win";
                Text line = UiKit.NewText(
                    _content,
                    "Entry",
                    entry.text,
                    34f,
                    UiFx.ToneColor(entry.tone),
                    emphasis ? UiKit.SemiBoldFont : UiKit.RegularFont,
                    TextAnchor.UpperLeft,
                    true);
                line.lineSpacing = 1.02f;
            }

            // Newest entries are at the top, so the default scroll position is already correct.
            _scroll.StopMovement();
            _scroll.verticalNormalizedPosition = 1f;
        }
    }
}
