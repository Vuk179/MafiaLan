using Mafia.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Mafia.App
{
    /// <summary>Landing screen: username, host and join entry points.</summary>
    public sealed class HomeView
    {
        public RectTransform Root { get; }

        private readonly MafiaApp _app;
        private InputField _nameInput;
        private Text _errorText;

        public HomeView(MafiaApp app, Transform parent)
        {
            _app = app;
            Root = UiKit.NewRect("HomeView", parent);
            Root.Fill();
            Build();
            Root.gameObject.SetActive(false);
        }

        private void Build()
        {
            Text title = UiKit.NewText(Root, "Title", "MAFIA", 180f, Palette.Text, UiKit.BoldFont, TextAnchor.MiddleCenter);
            title.rectTransform.StretchTop(60f, 60f, 300f, 210f);

            Text subtitle = UiKit.NewText(Root, "Subtitle", "Play with friends on the same Wi-Fi", 40f, Palette.Muted, UiKit.RegularFont, TextAnchor.MiddleCenter);
            subtitle.rectTransform.StretchTop(48f, 48f, 522f, 56f);

            Text nameLabel = UiKit.NewText(Root, "NameLabel", "Your name", 38f, Palette.Muted, UiKit.RegularFont, TextAnchor.MiddleLeft);
            nameLabel.rectTransform.StretchTop(76f, 72f, 680f, 50f);

            _nameInput = UiKit.NewInput(Root, "NameInput", "Enter your username", NameRules.MaxLength, Palette.Panel2);
            _nameInput.GetComponent<RectTransform>().StretchTop(72f, 72f, 738f, 128f);
            _nameInput.onValueChanged.AddListener(OnNameChanged);

            _errorText = UiKit.NewText(Root, "Error", string.Empty, 36f, Palette.Crimson, UiKit.RegularFont, TextAnchor.MiddleLeft);
            _errorText.rectTransform.StretchTop(76f, 72f, 878f, 48f);

            UiButton host = UiKit.NewButton(Root, "HostButton", "HOST A GAME", ButtonStyle.Primary, () => Submit(true), 50f);
            host.Rect.StretchTop(72f, 72f, 940f, 128f);

            UiButton join = UiKit.NewButton(Root, "JoinButton", "JOIN A GAME", ButtonStyle.Secondary, () => Submit(false), 50f);
            join.Rect.StretchTop(72f, 72f, 1088f, 128f);

            Text footnote = UiKit.NewText(
                Root,
                "Footnote",
                "Everyone joins on the same Wi-Fi.\nNo internet or account needed.",
                36f,
                Palette.Dim,
                UiKit.RegularFont,
                TextAnchor.UpperCenter,
                true);
            footnote.rectTransform.StretchTop(72f, 72f, 1290f, 110f);
            footnote.lineSpacing = 1.15f;
        }

        public void Show()
        {
            Root.gameObject.SetActive(true);
            _errorText.text = string.Empty;
            _nameInput.text = _app.Username;
        }

        public void Hide()
        {
            Root.gameObject.SetActive(false);
        }

        private void OnNameChanged(string _)
        {
            if (_errorText != null && _errorText.text.Length > 0) _errorText.text = string.Empty;
        }

        private void Submit(bool host)
        {
            if (!NameRules.IsValid(_nameInput.text, out string cleaned, out string error))
            {
                _errorText.text = error;
                return;
            }

            _nameInput.text = cleaned;
            _errorText.text = string.Empty;
            _app.SaveUsername(cleaned);

            if (host) _app.StartHosting();
            else _app.OpenJoin();
        }
    }
}
