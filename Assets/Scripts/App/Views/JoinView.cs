using System.Collections.Generic;
using System.Text;
using Mafia.Core;
using Mafia.Net;
using UnityEngine;
using UnityEngine.UI;

namespace Mafia.App
{
    /// <summary>Room browser: automatic UDP discovery on the Wi-Fi plus a manual IP fallback.</summary>
    public sealed class JoinView
    {
        private const float PollInterval = 0.4f;
        private const string LastIpKey = "mafia.lastip";

        public RectTransform Root { get; }

        private readonly MafiaApp _app;
        private LanDiscoveryBrowser _browser;
        private bool _discoveryFailed;

        private RectTransform _listContent;
        private GameObject _emptyState;
        private Text _statusText;
        private InputField _ipInput;
        private Text _errorText;

        private float _pollTimer;
        private float _dotTimer;
        private int _dotCount;
        private string _lastSignature = string.Empty;
        private readonly List<DiscoveredRoom> _rooms = new List<DiscoveredRoom>();

        public JoinView(MafiaApp app, Transform parent)
        {
            _app = app;
            Root = UiKit.NewRect("JoinView", parent);
            Root.Fill();
            Build();
            Root.gameObject.SetActive(false);
        }

        private void Build()
        {
            // Header
            UiButton back = UiKit.NewButton(Root, "BackButton", "< Back", ButtonStyle.Secondary, () => _app.BackToHomeFromJoin(), 40f);
            back.Rect.TopLeft(44f, 36f, 176f, 88f);

            Text title = UiKit.NewText(Root, "Title", "Join game", 72f, Palette.Text, UiKit.BoldFont, TextAnchor.MiddleCenter);
            title.rectTransform.TopCenter(0f, 36f, 520f, 88f);

            // Nearby rooms
            Text nearbyLabel = UiKit.NewText(Root, "NearbyLabel", "Rooms nearby", 38f, Palette.Muted, UiKit.SemiBoldFont, TextAnchor.MiddleLeft);
            nearbyLabel.rectTransform.TopLeft(48f, 152f, 360f, 48f);

            _statusText = UiKit.NewText(Root, "ScanStatus", "Searching", 34f, Palette.Dim, UiKit.RegularFont, TextAnchor.MiddleRight);
            _statusText.rectTransform.TopRight(48f, 152f, 380f, 48f);

            Image listCard = UiKit.NewRounded(Root, "RoomListCard", Palette.Panel, true);
            listCard.rectTransform.StretchBetween(44f, 44f, 214f, 500f);

            ScrollRect scroll = UiKit.NewScroll(listCard.transform, "Scroll", out _listContent, 12f, new RectOffset(14, 14, 14, 14));
            scroll.GetComponent<RectTransform>().Fill();

            _emptyState = UiKit.NewRect("EmptyState", listCard.transform).gameObject;
            var emptyRt = (RectTransform)_emptyState.transform;
            emptyRt.StretchBetween(36f, 36f, 60f, 60f);
            Text emptyTitle = UiKit.NewText(emptyRt, "EmptyTitle", "Searching for hosts on your Wi-Fi…", 44f, Palette.Text, UiKit.BoldFont, TextAnchor.MiddleCenter, true);
            emptyTitle.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            emptyTitle.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            emptyTitle.rectTransform.offsetMin = new Vector2(0f, 30f);
            emptyTitle.rectTransform.offsetMax = new Vector2(0f, 110f);
            emptyTitle.lineSpacing = 1.1f;

            Text emptyBody = UiKit.NewText(
                emptyRt,
                "EmptyBody",
                "Ask the host to start a game.\nBoth phones must be on the same Wi-Fi.\nRooms show up here automatically.",
                38f,
                Palette.Muted,
                UiKit.RegularFont,
                TextAnchor.UpperCenter,
                true);
            emptyBody.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            emptyBody.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            emptyBody.rectTransform.offsetMin = new Vector2(0f, -200f);
            emptyBody.rectTransform.offsetMax = new Vector2(0f, 10f);
            emptyBody.lineSpacing = 1.18f;

            // Manual IP
            Image manual = UiKit.NewRounded(Root, "ManualCard", Palette.Panel, false);
            manual.rectTransform.StretchBottom(44f, 44f, 56f, 400f);

            Text manualTitle = UiKit.NewText(manual.transform, "ManualTitle", "Or join by IP address", 38f, Palette.Muted, UiKit.SemiBoldFont, TextAnchor.MiddleLeft);
            manualTitle.rectTransform.StretchTop(32f, 32f, 26f, 46f);

            _ipInput = UiKit.NewInput(manual.transform, "IpInput", "192.168.1.42", 15, Palette.Panel2);
            _ipInput.GetComponent<RectTransform>().StretchTop(32f, 268f, 86f, 120f);
            _ipInput.contentType = InputField.ContentType.Standard;
            _ipInput.onValueChanged.AddListener(OnIpChanged);

            UiButton join = UiKit.NewButton(manual.transform, "JoinByIpButton", "JOIN", ButtonStyle.Primary, SubmitManualIp, 46f);
            join.Rect.TopRight(32f, 86f, 220f, 120f);

            Text hint = UiKit.NewText(manual.transform, "Hint", "The host's IP address is shown in their lobby.", 34f, Palette.Dim, UiKit.RegularFont, TextAnchor.UpperLeft, true);
            hint.rectTransform.StretchTop(32f, 32f, 222f, 84f);

            _errorText = UiKit.NewText(manual.transform, "Error", string.Empty, 34f, Palette.Crimson, UiKit.RegularFont, TextAnchor.MiddleLeft);
            _errorText.rectTransform.StretchTop(32f, 32f, 318f, 48f);
        }

        public void Show()
        {
            Root.gameObject.SetActive(true);
            _errorText.text = string.Empty;
            _lastSignature = string.Empty;
            _rooms.Clear();
            _pollTimer = PollInterval;
            _discoveryFailed = false;
            UiKit.ClearChildren(_listContent);

            string lastIp = PlayerPrefs.GetString(LastIpKey, string.Empty);
            _ipInput.text = lastIp;

            StartBrowser();
            RefreshRooms(true);
        }

        public void Hide()
        {
            Root.gameObject.SetActive(false);
            StopBrowser();
        }

        private void StartBrowser()
        {
            StopBrowser();
            try
            {
                _browser = new LanDiscoveryBrowser(GameConstants.DiscoveryPort);
                _browser.Start();
            }
            catch (System.Exception)
            {
                _browser = null;
                _discoveryFailed = true;
            }
        }

        private void StopBrowser()
        {
            if (_browser == null) return;
            try { _browser.Stop(); } catch { }
            _browser = null;
        }

        public void Tick(float deltaSeconds)
        {
            _dotTimer += deltaSeconds;
            if (_dotTimer >= 0.32f)
            {
                _dotTimer = 0f;
                _dotCount = (_dotCount + 1) % 4;
            }

            _pollTimer += deltaSeconds;
            if (_pollTimer >= PollInterval)
            {
                _pollTimer = 0f;
                RefreshRooms(false);
            }

            UpdateStatus();
        }

        private void UpdateStatus()
        {
            string dots = new string('.', _dotCount);
            if (_discoveryFailed)
            {
                _statusText.text = "Search not available";
                _statusText.color = Palette.Crimson;
            }
            else if (_rooms.Count == 0)
            {
                _statusText.text = "Searching" + dots;
                _statusText.color = Palette.Dim;
            }
            else
            {
                _statusText.text = _rooms.Count + (_rooms.Count == 1 ? " room found" : " rooms found");
                _statusText.color = Palette.GreenLight;
            }
        }

        private void RefreshRooms(bool force)
        {
            _rooms.Clear();
            if (_browser != null)
            {
                List<DiscoveredRoom> found = _browser.GetRooms();
                if (found != null) _rooms.AddRange(found);
            }

            var sb = new StringBuilder();
            foreach (DiscoveredRoom room in _rooms)
            {
                sb.Append(room.Key).Append('@').Append(room.Address).Append('|').Append(room.RoomCode).Append('|').Append(room.HostName).Append('|').Append(room.Players).Append('\n');
            }
            string signature = _discoveryFailed + "#" + sb;
            if (!force && signature == _lastSignature) return;
            _lastSignature = signature;

            RebuildList();
        }

        private void RebuildList()
        {
            UiKit.ClearChildren(_listContent);
            bool hasRooms = _rooms.Count > 0;
            if (_emptyState != null) _emptyState.SetActive(!hasRooms);
            if (!hasRooms) return;

            foreach (DiscoveredRoom room in _rooms)
            {
                bool full = room.Players >= room.MaxPlayers;
                DiscoveredRoom captured = room;

                Image row = UiKit.NewListRow(_listContent, "Room", 124f, Palette.Panel2, 10f, true);
                if (!full) UiFx.MakeRowClickable(row, () => JoinDiscovered(captured));

                Text hostName = UiKit.NewText(row.transform, "HostName", room.HostName, 44f, Palette.Text, UiKit.BoldFont, TextAnchor.MiddleLeft);
                hostName.rectTransform.StretchTop(28f, 190f, 14f, 50f);

                string sub = "Room " + room.RoomCode + "  ·  " + room.Players + " / " + room.MaxPlayers + " players";
                Text subText = UiKit.NewText(row.transform, "Sub", sub, 34f, Palette.Muted, UiKit.RegularFont, TextAnchor.MiddleLeft);
                subText.rectTransform.StretchTop(28f, 190f, 64f, 42f);

                if (full)
                {
                    UiButton fullButton = UiKit.NewButton(row.transform, "FullButton", "FULL", ButtonStyle.Secondary, null, 40f);
                    fullButton.Rect.TopRight(20f, 24f, 152f, 76f);
                    fullButton.SetInteractable(false);
                }
                else
                {
                    UiButton joinButton = UiKit.NewButton(row.transform, "JoinButton", "JOIN", ButtonStyle.Primary, () => JoinDiscovered(captured), 40f);
                    joinButton.Rect.TopRight(20f, 24f, 152f, 76f);
                }
            }
        }

        private void JoinDiscovered(DiscoveredRoom room)
        {
            if (room == null) return;
            PlayerPrefs.SetString(LastIpKey, room.Address);
            _app.JoinRoom(room.Address, room.TcpPort);
        }

        private void OnIpChanged(string _)
        {
            if (_errorText != null && _errorText.text.Length > 0) _errorText.text = string.Empty;
        }

        private void SubmitManualIp()
        {
            string raw = (_ipInput.text ?? string.Empty).Trim();
            if (!NetUtil.IsValidIPv4(raw))
            {
                _errorText.text = "Enter a valid IP address, like 192.168.1.42.";
                return;
            }

            _ipInput.text = raw;
            _errorText.text = string.Empty;
            PlayerPrefs.SetString(LastIpKey, raw);
            _app.JoinRoom(raw, GameConstants.TcpPort);
        }
    }
}
