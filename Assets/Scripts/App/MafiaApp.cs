using System;
using System.Collections.Generic;
using Mafia.Core;
using Mafia.Net;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Mafia.App
{
    /// <summary>
    /// Application root. Bootstraps itself into any scene, builds the canvas and
    /// all views in code, and owns whichever session (host or client) is active.
    /// </summary>
    public sealed class MafiaApp : MonoBehaviour
    {
        private enum ScreenId
        {
            Home,
            Join,
            Lobby,
            Game
        }

        private const string UsernameKey = "mafia.username";
        private const float ToastDuration = 2.6f;

        private static MafiaApp _instance;

        private string _username;

        // UI scaffolding
        private RectTransform _viewRoot;
        private ModalLayer _modalLayer;
        private HomeView _homeView;
        private JoinView _joinView;
        private LobbyView _lobbyView;
        private GameView _gameView;

        private RectTransform _loadingRoot;
        private Text _loadingTitle;
        private Text _loadingDetail;
        private UiButton _loadingCancel;
        private Action _loadingCancelAction;

        private CanvasGroup _toastGroup;
        private Text _toastText;
        private float _toastTimer;

        // Sessions
        private HostSession _host;
        private ClientSession _client;
        private LobbyStateDto _lastLobby;
        private ScreenId _screen = ScreenId.Home;

        public string Username => _username;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (_instance != null) return;
            MafiaApp existing = FindFirstObjectByType<MafiaApp>();
            if (existing != null) return;
            var go = new GameObject("MafiaApp");
            go.AddComponent<MafiaApp>();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);

            InitUsername();
            BuildUi();
            GoToHome();
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
            CloseSessions();
        }

        private void OnApplicationQuit()
        {
            CloseSessions();
        }

        // ------------------------------------------------------------------
        // Bootstrapping the interface
        // ------------------------------------------------------------------

        private void InitUsername()
        {
            string stored = PlayerPrefs.GetString(UsernameKey, string.Empty);
            if (NameRules.IsValid(stored, out string cleaned, out _))
            {
                _username = cleaned;
                return;
            }

            _username = NameRules.RandomName(new System.Random());
            PlayerPrefs.SetString(UsernameKey, _username);
            PlayerPrefs.Save();
        }

        public void SaveUsername(string name)
        {
            if (!NameRules.IsValid(name, out string cleaned, out _)) return;
            _username = cleaned;
            PlayerPrefs.SetString(UsernameKey, cleaned);
            PlayerPrefs.Save();
        }

        private void BuildUi()
        {
            UiKit.Init();

            if (Application.isMobilePlatform)
            {
                Screen.orientation = ScreenOrientation.Portrait;
            }
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            Application.runInBackground = true;

            // Canvas
            var canvasGo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.pixelPerfect = false;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;
            scaler.referencePixelsPerUnit = 100f;

            if (FindFirstObjectByType<EventSystem>() == null)
            {
                var eventSystem = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
                eventSystem.transform.SetParent(transform, false);
            }

            // Background (full canvas, including behind notches)
            RectTransform background = UiKit.NewRect("Background", canvasGo.transform);
            background.Fill();
            var bgImage = background.gameObject.AddComponent<Image>();
            bgImage.color = Palette.Bg;
            bgImage.raycastTarget = false;

            // Safe area + centred column for views
            RectTransform safeArea = UiKit.NewRect("SafeArea", background);
            safeArea.Fill();
            safeArea.gameObject.AddComponent<SafeAreaFitter>();

            RectTransform column = UiKit.NewRect("Column", safeArea);
            column.Fill();
            var columnFitter = column.gameObject.AddComponent<MaxWidthFitter>();
            columnFitter.maxWidth = 1080f;

            _viewRoot = UiKit.NewRect("Views", column);
            _viewRoot.Fill();

            _homeView = new HomeView(this, _viewRoot);
            _joinView = new JoinView(this, _viewRoot);
            _lobbyView = new LobbyView(this, _viewRoot);
            _gameView = new GameView(this, _viewRoot);

            _modalLayer = new ModalLayer(background);
            BuildLoadingLayer(background);
            BuildToastLayer(background);
        }

        private void BuildLoadingLayer(RectTransform parent)
        {
            _loadingRoot = UiKit.NewRect("LoadingLayer", parent);
            _loadingRoot.Fill();

            var overlay = _loadingRoot.gameObject.AddComponent<Image>();
            overlay.color = Palette.Overlay;
            overlay.raycastTarget = true;

            Image card = UiKit.NewRounded(_loadingRoot, "LoadingCard", Palette.Panel, true);
            card.rectTransform.anchorMin = card.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            card.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            card.rectTransform.anchoredPosition = Vector2.zero;
            card.rectTransform.sizeDelta = new Vector2(720f, 440f);

            _loadingTitle = UiKit.NewText(card.transform, "Title", "Connecting", 64f, Palette.Text, UiKit.BoldFont, TextAnchor.MiddleCenter);
            _loadingTitle.rectTransform.StretchTop(36f, 36f, 42f, 84f);

            _loadingDetail = UiKit.NewText(card.transform, "Detail", string.Empty, 38f, Palette.Muted, UiKit.RegularFont, TextAnchor.UpperCenter, true);
            _loadingDetail.rectTransform.StretchTop(44f, 44f, 142f, 140f);
            _loadingDetail.lineSpacing = 1.15f;

            _loadingCancel = UiKit.NewButton(card.transform, "CancelButton", "CANCEL", ButtonStyle.Secondary, OnLoadingCancelClicked, 44f);
            _loadingCancel.Rect.BottomCenter(0f, 40f, 360f, 108f);

            _loadingRoot.gameObject.SetActive(false);
        }

        private void BuildToastLayer(RectTransform parent)
        {
            RectTransform toastRoot = UiKit.NewRect("ToastLayer", parent);
            toastRoot.Fill();

            Image panel = UiKit.NewRounded(toastRoot, "Toast", Palette.Panel2, false);
            panel.rectTransform.BottomCenter(0f, 120f, 820f, 104f);
            panel.gameObject.AddComponent<CanvasGroup>();
            _toastGroup = panel.GetComponent<CanvasGroup>();
            _toastGroup.alpha = 0f;
            _toastGroup.blocksRaycasts = false;
            _toastGroup.interactable = false;

            _toastText = UiKit.NewText(panel.transform, "Text", string.Empty, 36f, Palette.Text, UiKit.MediumFont, TextAnchor.MiddleCenter, true);
            _toastText.rectTransform.Fill(28f, 8f, 28f, 8f);
            _toastText.verticalOverflow = VerticalWrapMode.Truncate;
        }

        // ------------------------------------------------------------------
        // Main loop
        // ------------------------------------------------------------------

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            if (_host != null) _host.Tick(dt);
            if (_client != null) _client.Tick(dt);

            if (_screen == ScreenId.Join) _joinView.Tick(dt);

            UpdateToast(dt);
            HandleBackButton();
        }

        private void UpdateToast(float dt)
        {
            if (_toastTimer <= 0f) return;
            _toastTimer -= dt;
            if (_toastTimer <= 0f)
            {
                _toastTimer = 0f;
                _toastGroup.alpha = 0f;
            }
            else
            {
                _toastGroup.alpha = Mathf.Clamp01(_toastTimer / 0.35f);
            }
        }

        private void HandleBackButton()
        {
            if (!Input.GetKeyDown(KeyCode.Escape)) return;

            if (_loadingRoot != null && _loadingRoot.gameObject.activeSelf)
            {
                if (_loadingCancelAction != null) OnLoadingCancelClicked();
                return;
            }

            if (_modalLayer != null && _modalLayer.IsOpen)
            {
                _modalLayer.Close();
                return;
            }

            switch (_screen)
            {
                case ScreenId.Join:
                    BackToHomeFromJoin();
                    break;
                case ScreenId.Lobby:
                case ScreenId.Game:
                    AskLeaveRoom();
                    break;
            }
        }

        // ------------------------------------------------------------------
        // Feedback helpers (used by views)
        // ------------------------------------------------------------------

        public void Toast(string message)
        {
            if (string.IsNullOrEmpty(message) || _toastText == null) return;
            _toastText.text = message;
            _toastTimer = ToastDuration;
            _toastGroup.alpha = 1f;
        }

        private void ShowLoading(string title, string detail, string cancelLabel, Action onCancel)
        {
            _modalLayer?.Close();
            _loadingTitle.text = title;
            _loadingDetail.text = detail;
            _loadingCancelAction = onCancel;
            bool hasCancel = onCancel != null && !string.IsNullOrEmpty(cancelLabel);
            _loadingCancel.gameObject.SetActive(hasCancel);
            if (hasCancel) _loadingCancel.SetLabel(cancelLabel);
            _loadingRoot.SetAsLastSibling();
            _loadingRoot.gameObject.SetActive(true);
        }

        private void HideLoading()
        {
            if (_loadingRoot == null) return;
            _loadingCancelAction = null;
            _loadingRoot.gameObject.SetActive(false);
        }

        private void OnLoadingCancelClicked()
        {
            Action action = _loadingCancelAction;
            if (action != null) action();
        }

        // ------------------------------------------------------------------
        // Navigation between screens
        // ------------------------------------------------------------------

        private void GoToHome()
        {
            _screen = ScreenId.Home;
            _lobbyView.Hide();
            _joinView.Hide();
            _gameView.Hide();
            _homeView.Show();
        }

        public void OpenJoin()
        {
            _modalLayer?.Close();
            _screen = ScreenId.Join;
            _homeView.Hide();
            _lobbyView.Hide();
            _gameView.Hide();
            _joinView.Show();
        }

        public void BackToHomeFromJoin()
        {
            GoToHome();
        }

        private void ShowLobby(LobbyStateDto state)
        {
            if (state == null) return;
            HideLoading();
            _lastLobby = state;
            _screen = ScreenId.Lobby;

            _homeView.Hide();
            _joinView.Hide();
            _gameView.Hide();

            bool isHost = _host != null;
            string myId = isHost ? _host.PlayerId : (_client != null ? _client.PlayerId : string.Empty);
            _lobbyView.Show();
            _lobbyView.Refresh(state, isHost, myId);
        }

        private void ShowGame(GameSnapshot snapshot)
        {
            if (snapshot == null) return;
            HideLoading();
            _screen = ScreenId.Game;

            _homeView.Hide();
            _joinView.Hide();
            _lobbyView.Hide();
            _gameView.Show(snapshot, _host != null);

            // Keep an open notebook in sync when a fresh snapshot lands (new notes, phase changes).
            if (_modalLayer != null && _modalLayer.IsOpenNamed(ModalLayer.NotebookModalName))
            {
                _modalLayer.UpdateNotebook(snapshot.notes ?? new string[0], AliveOthers(snapshot));
            }
        }

        // ------------------------------------------------------------------
        // Hosting
        // ------------------------------------------------------------------

        public void StartHosting()
        {
            CloseSessions();
            _modalLayer?.Close();

            _host = new HostSession();
            _host.LobbyUpdated += OnHostLobbyUpdated;
            _host.SnapshotUpdated += OnHostSnapshotUpdated;

            if (!_host.Start(_username, out string error))
            {
                CloseSessions();
                GoToHome();
                Toast(error ?? "Could not open the room.");
            }
        }

        private void OnHostLobbyUpdated(LobbyStateDto state)
        {
            if (_host == null) return;
            ShowLobby(state);
        }

        private void OnHostSnapshotUpdated(GameSnapshot snapshot)
        {
            if (_host == null) return;
            ShowGame(snapshot);
        }

        public void OpenSettingsModal()
        {
            if (_host == null) return;
            LobbyStateDto state = _lastLobby ?? _host.BuildLobbyState();
            _modalLayer.ShowSettings(state.settings, Mathf.Max(1, state.maxMafia), settings =>
            {
                if (_host == null) return;
                if (!_host.UpdateSettings(settings, out string error)) Toast(error ?? "Could not save settings.");
            });
        }

        public void HostStartGame()
        {
            if (_host == null) return;
            if (!_host.StartGame(out string error)) Toast(error ?? "The game could not start.");
        }

        public void HostKick(string playerId)
        {
            if (_host == null) return;
            if (!_host.KickPlayer(playerId, out string error)) Toast(error ?? "Could not remove that player.");
        }

        public void AskEndDay()
        {
            if (_host == null) return;
            _modalLayer.ShowConfirm(
                "End the day?",
                "Voting closes right now. The player with the most votes is eliminated. On a tie, nobody is eliminated.",
                "END DAY",
                false,
                () =>
                {
                    if (_host == null) return;
                    if (!_host.EndDay(out string error)) Toast(error ?? "The day could not be ended.");
                });
        }

        public void HostReturnToLobby()
        {
            if (_host == null) return;
            if (!_host.ReturnToLobby(out string error)) Toast(error ?? "Could not return to the lobby.");
        }

        // ------------------------------------------------------------------
        // Joining
        // ------------------------------------------------------------------

        public void JoinRoom(string address, int port)
        {
            if (_client != null || _host != null) return;
            if (string.IsNullOrWhiteSpace(address))
            {
                Toast("Enter the host's IP address.");
                return;
            }

            _modalLayer?.Close();

            _client = new ClientSession();
            _client.LobbyUpdated += OnClientLobbyUpdated;
            _client.SnapshotUpdated += OnClientSnapshotUpdated;
            _client.JoinFailed += OnClientJoinFailed;
            _client.RoomClosed += OnClientRoomClosed;
            _client.Disconnected += OnClientDisconnected;
            _client.ErrorNotice += OnClientError;

            string where = port == GameConstants.TcpPort ? address : address + ":" + port;
            ShowLoading("Connecting", "Reaching the host at " + where + "…\nMake sure both phones are on the same Wi-Fi.", "CANCEL", CancelJoin);

            try
            {
                _client.Connect(address, port, _username);
            }
            catch (Exception ex)
            {
                TeardownClient();
                HideLoading();
                Toast(ex.Message);
            }
        }

        private void CancelJoin()
        {
            TeardownClient();
            HideLoading();
        }

        private void OnClientLobbyUpdated(LobbyStateDto lobby)
        {
            if (_client == null) return;
            ShowLobby(lobby);
        }

        private void OnClientSnapshotUpdated(GameSnapshot snapshot)
        {
            if (_client == null) return;
            ShowGame(snapshot);
        }

        private void OnClientJoinFailed(string reason)
        {
            TeardownClient();
            HideLoading();
            Toast(string.IsNullOrEmpty(reason) ? "Could not join the room." : reason);
        }

        private void OnClientRoomClosed(string reason)
        {
            if (_client == null) return;
            TeardownClient();
            HideLoading();
            _modalLayer?.Close();
            GoToHome();
            if (!string.IsNullOrEmpty(reason)) Toast(reason);
        }

        private void OnClientDisconnected(string reason)
        {
            if (_client == null) return;
            TeardownClient();
            HideLoading();
            _modalLayer?.Close();
            GoToHome();
            Toast(string.IsNullOrEmpty(reason) ? "Connection to the host was lost." : reason);
        }

        private void OnClientError(string message)
        {
            Toast(message);
        }

        // ------------------------------------------------------------------
        // Leaving
        // ------------------------------------------------------------------

        public void AskLeaveRoom()
        {
            bool hosting = _host != null;
            if (!hosting && _client == null)
            {
                GoToHome();
                return;
            }

            _modalLayer.ShowConfirm(
                hosting ? "Close the room?" : "Leave the room?",
                hosting
                    ? "Everyone connected will be disconnected and sent back to the home screen."
                    : "You will leave the lobby. You can join again from the Join screen.",
                hosting ? "CLOSE ROOM" : "LEAVE",
                true,
                LeaveRoom);
        }

        private void LeaveRoom()
        {
            bool hosting = _host != null;
            CloseSessions();
            HideLoading();
            GoToHome();
            Toast(hosting ? "Room closed." : "You left the room.");
        }

        private void TeardownClient()
        {
            if (_client == null) return;
            ClientSession client = _client;
            _client = null;
            client.LobbyUpdated -= OnClientLobbyUpdated;
            client.SnapshotUpdated -= OnClientSnapshotUpdated;
            client.JoinFailed -= OnClientJoinFailed;
            client.RoomClosed -= OnClientRoomClosed;
            client.Disconnected -= OnClientDisconnected;
            client.ErrorNotice -= OnClientError;
            try { client.Leave(); } catch { }
        }

        private void CloseSessions()
        {
            if (_host != null)
            {
                HostSession host = _host;
                _host = null;
                host.LobbyUpdated -= OnHostLobbyUpdated;
                host.SnapshotUpdated -= OnHostSnapshotUpdated;
                try { host.Close(); } catch { }
            }

            TeardownClient();
            _lastLobby = null;
        }

        // ------------------------------------------------------------------
        // Gameplay intents
        // ------------------------------------------------------------------

        public void SubmitVote(string choice)
        {
            if (string.IsNullOrEmpty(choice)) return;

            if (_host != null)
            {
                if (!_host.SubmitVote(choice, out string error)) Toast(error ?? "Your vote could not be submitted.");
            }
            else if (_client != null)
            {
                if (!_client.SendVote(choice)) Toast("You are not connected to the host.");
            }
        }

        public void SubmitNightAction(string[] targets)
        {
            if (_host != null)
            {
                if (!_host.SubmitNightAction(targets, out string error)) Toast(error ?? "Your action could not be submitted.");
            }
            else if (_client != null)
            {
                if (!_client.SendNightAction(targets)) Toast("You are not connected to the host.");
            }
        }

        /// <summary>Shares a tentative bad-team pick on the live team board (best effort, no toasts).</summary>
        public void SubmitNightDraft(string[] targets)
        {
            if (_host != null)
            {
                _host.SubmitNightDraft(targets, out _);
            }
            else if (_client != null)
            {
                _client.SendNightDraft(targets);
            }
        }

        /// <summary>Saves the Citizen night check-in: who they trust and who they don't (empty = unset).</summary>
        public void SubmitNightNote(string trustId, string distrustId)
        {
            if (_host != null)
            {
                if (!_host.SubmitNightNote(trustId, distrustId, out string error)) Toast(error ?? "Your note could not be saved.");
            }
            else if (_client != null)
            {
                if (!_client.SendNightNote(trustId, distrustId)) Toast("You are not connected to the host.");
            }
        }

        /// <summary>
        /// Opens the private notebook. Any living player can open it at any time to read
        /// notes and add "I trust" / "I don't trust" notes about another living player.
        /// </summary>
        public void ShowNotebook(GameSnapshot snapshot)
        {
            if (snapshot == null) return;
            _modalLayer?.ShowNotebook(snapshot.notes ?? new string[0], AliveOthers(snapshot), AddNotebookNote);
        }

        /// <summary>Saves one trust/distrust notebook note about a living player.</summary>
        public void AddNotebookNote(bool trust, string targetId)
        {
            if (_host != null)
            {
                if (!_host.SubmitNoteAdd(trust, targetId, out string error)) Toast(error ?? "Your note could not be saved.");
            }
            else if (_client != null)
            {
                if (!_client.SendNoteAdd(trust, targetId)) Toast("You are not connected to the host.");
            }
        }

        private static GamePlayerView[] AliveOthers(GameSnapshot snapshot)
        {
            var list = new List<GamePlayerView>();
            GamePlayerView[] players = snapshot.players ?? new GamePlayerView[0];
            foreach (GamePlayerView p in players)
            {
                if (p != null && p.alive && !p.isYou) list.Add(p);
            }
            return list.ToArray();
        }

        /// <summary>Opens the Citizen night check-in popup and saves the answer through SubmitNightNote.</summary>
        public void ShowNightCheckIn(GamePlayerView[] others, string trustId, string distrustId)
        {
            _modalLayer?.ShowNightCheckIn(others, trustId, distrustId, (trust, distrust) => SubmitNightNote(trust, distrust));
        }

        public void CloseNightCheckInIfOpen()
        {
            _modalLayer?.CloseIfNamed(ModalLayer.NightCheckInModalName);
        }
    }
}
