using Mafia.Core;
using Mafia.Net;
using UnityEngine;
using UnityEngine.UI;

namespace Mafia.App
{
    /// <summary>
    /// Shared waiting room for host and clients. The host sees kick buttons and
    /// start/settings controls; clients see live player and settings updates.
    /// </summary>
    public sealed class LobbyView
    {
        public RectTransform Root { get; }

        private readonly MafiaApp _app;

        private Text _roomCodeText;
        private Text _playerCountText;
        private Text _infoText;

        private RectTransform _playersContent;
        private Text _settingsSummary;
        private UiButton _editButton;
        private Text _blockedText;
        private UiButton _startButton;
        private GameObject _waitingBar;

        private bool _isHost;

        public LobbyView(MafiaApp app, Transform parent)
        {
            _app = app;
            Root = UiKit.NewRect("LobbyView", parent);
            Root.Fill();
            Build();
            Root.gameObject.SetActive(false);
        }

        private void Build()
        {
            // Header
            UiButton leave = UiKit.NewButton(Root, "LeaveButton", "< Leave", ButtonStyle.Secondary, () => _app.AskLeaveRoom(), 40f);
            leave.Rect.TopLeft(40f, 34f, 190f, 84f);

            Text title = UiKit.NewText(Root, "Title", "Lobby", 72f, Palette.Text, UiKit.BoldFont, TextAnchor.MiddleCenter);
            title.rectTransform.TopCenter(0f, 34f, 360f, 84f);

            // Room card
            Image roomCard = UiKit.NewRounded(Root, "RoomCard", Palette.Panel, false);
            roomCard.rectTransform.StretchTop(44f, 44f, 138f, 286f);

            Text codeLabel = UiKit.NewText(roomCard.transform, "CodeLabel", "Room code", 36f, Palette.Muted, UiKit.RegularFont, TextAnchor.MiddleLeft);
            codeLabel.rectTransform.TopLeft(32f, 22f, 300f, 46f);

            _playerCountText = UiKit.NewText(roomCard.transform, "PlayerCount", "1 / 16 players", 36f, Palette.Muted, UiKit.RegularFont, TextAnchor.MiddleRight);
            _playerCountText.rectTransform.TopRight(32f, 22f, 360f, 46f);

            _roomCodeText = UiKit.NewText(roomCard.transform, "RoomCode", "ABC123", 100f, Palette.Green, UiKit.BoldFont, TextAnchor.MiddleLeft);
            _roomCodeText.rectTransform.TopLeft(30f, 66f, 480f, 122f);

            _infoText = UiKit.NewText(roomCard.transform, "Info", string.Empty, 38f, Palette.Text, UiKit.RegularFont, TextAnchor.MiddleLeft);
            _infoText.rectTransform.StretchTop(32f, 32f, 208f, 52f);

            // Players
            Text playersLabel = UiKit.NewText(Root, "PlayersLabel", "Players", 38f, Palette.Muted, UiKit.SemiBoldFont, TextAnchor.MiddleLeft);
            playersLabel.rectTransform.TopLeft(48f, 446f, 300f, 48f);

            Image listCard = UiKit.NewRounded(Root, "PlayersCard", Palette.Panel, true);
            listCard.rectTransform.StretchBetween(44f, 44f, 500f, 456f);
            ScrollRect scroll = UiKit.NewScroll(listCard.transform, "Scroll", out _playersContent, 12f, new RectOffset(12, 12, 12, 12));
            scroll.GetComponent<RectTransform>().Fill();

            // Settings card (bottom)
            Image settingsCard = UiKit.NewRounded(Root, "SettingsCard", Palette.Panel, false);
            settingsCard.rectTransform.StretchBottom(44f, 44f, 222f, 222f);

            Text settingsLabel = UiKit.NewText(settingsCard.transform, "SettingsLabel", "Game settings", 38f, Palette.Muted, UiKit.SemiBoldFont, TextAnchor.MiddleLeft);
            settingsLabel.rectTransform.TopLeft(30f, 14f, 300f, 46f);

            _editButton = UiKit.NewButton(settingsCard.transform, "EditButton", "EDIT", ButtonStyle.Secondary, () => _app.OpenSettingsModal(), 38f);
            _editButton.Rect.TopRight(20f, 12f, 156f, 72f);

            _settingsSummary = UiKit.NewText(settingsCard.transform, "SettingsSummary", string.Empty, 34f, Palette.Text, UiKit.RegularFont, TextAnchor.UpperLeft);
            _settingsSummary.rectTransform.StretchTop(30f, 30f, 68f, 144f);
            _settingsSummary.lineSpacing = 1.06f;

            // Blocked-start hint
            _blockedText = UiKit.NewText(Root, "BlockedText", string.Empty, 38f, Palette.Gold, UiKit.RegularFont, TextAnchor.MiddleCenter);
            _blockedText.rectTransform.StretchBottom(44f, 44f, 168f, 48f);

            // Host footer
            _startButton = UiKit.NewButton(Root, "StartButton", "START GAME", ButtonStyle.Primary, () => _app.HostStartGame(), 50f);
            _startButton.Rect.StretchBottom(44f, 44f, 44f, 116f);

            // Client footer
            Image waiting = UiKit.NewRounded(Root, "WaitingBar", Palette.Panel2, false);
            waiting.rectTransform.StretchBottom(44f, 44f, 44f, 116f);
            Text waitingText = UiKit.NewText(waiting.transform, "Text", "Waiting for the host to start…", 40f, Palette.Muted, UiKit.RegularFont, TextAnchor.MiddleCenter);
            waitingText.rectTransform.Fill(16f, 0f, 16f, 0f);
            _waitingBar = waiting.gameObject;
        }

        public void Show()
        {
            Root.gameObject.SetActive(true);
        }

        public void Hide()
        {
            Root.gameObject.SetActive(false);
        }

        public void Refresh(LobbyStateDto state, bool isHost, string myPlayerId)
        {
            if (state == null) return;
            _isHost = isHost;
            Root.gameObject.SetActive(true);

            _roomCodeText.text = string.IsNullOrEmpty(state.roomCode) ? "------" : state.roomCode;
            int maxPlayers = state.maxPlayers > 0 ? state.maxPlayers : GameConstants.MaxPlayers;
            _playerCountText.text = state.players.Length + " / " + maxPlayers + " players";

            bool showIp = NetUtil.IsValidIPv4(state.hostIp);
            int port = state.tcpPort > 0 ? state.tcpPort : GameConstants.TcpPort;
            _infoText.text = showIp
                ? "<color=#7D7D7D>Host IP</color>  " + state.hostIp + "     <color=#7D7D7D>Port</color>  " + port
                : "<color=#7D7D7D>Host IP</color>  See host screen";

            _editButton.gameObject.SetActive(isHost);
            _startButton.gameObject.SetActive(isHost);
            _waitingBar.SetActive(!isHost);

            if (isHost)
            {
                bool canStart = state.canStart;
                _startButton.SetInteractable(canStart);
                bool hasReason = !canStart && !string.IsNullOrEmpty(state.startBlockedReason);
                _blockedText.text = hasReason ? state.startBlockedReason : string.Empty;
            }
            else
            {
                _blockedText.text = string.Empty;
            }

            GameSettings settings = state.settings ?? new GameSettings();
            _settingsSummary.text = settings.FormatSummary();

            RebuildPlayers(state, isHost, myPlayerId);
        }

        private void RebuildPlayers(LobbyStateDto state, bool isHost, string myPlayerId)
        {
            UiKit.ClearChildren(_playersContent);
            LobbyPlayerDto[] players = state.players ?? new LobbyPlayerDto[0];

            foreach (LobbyPlayerDto player in players)
            {
                bool isMe = player.id == myPlayerId;
                bool canKick = isHost && !player.isHost && !isMe;
                LobbyPlayerDto captured = player;

                Image row = UiKit.NewListRow(_playersContent, "Player", 108f, Palette.Panel2, 10f, false);

                float right = canKick ? 166f : 28f;

                Text name = UiKit.NewText(row.transform, "Name", player.name, 44f, player.connected ? Palette.Text : Palette.Dim, UiKit.BoldFont, TextAnchor.MiddleLeft);
                name.rectTransform.StretchTop(28f, right, 0f, 108f);

                string tag = string.Empty;
                if (player.isHost) tag = player.connected ? "Host" : "Host · Disconnected";
                else if (!player.connected) tag = "Disconnected";
                else if (isMe) tag = "You";

                if (tag.Length > 0)
                {
                    Text status = UiKit.NewText(row.transform, "Status", tag, 34f, isMe ? Palette.GreenLight : Palette.Muted, UiKit.RegularFont, TextAnchor.MiddleRight);
                    status.rectTransform.TopRight(right, 0f, 320f, 108f);
                }

                if (canKick)
                {
                    UiButton kick = UiKit.NewButton(row.transform, "KickButton", "KICK", ButtonStyle.Danger, () => _app.HostKick(captured.id), 36f);
                    kick.Rect.TopRight(18f, 18f, 124f, 72f);
                }
            }
        }
    }
}
