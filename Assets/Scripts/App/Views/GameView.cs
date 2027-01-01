using System.Collections.Generic;
using Mafia.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Mafia.App
{
    /// <summary>
    /// In-game screen shared by host and clients. Renders a personalized
    /// <see cref="GameSnapshot"/>: day voting, night actions and game over.
    /// </summary>
    public sealed class GameView
    {
        private const float FooterHeight = 112f;
        private const float FeedGap = 14f;
        private const float NightFeedHeight = 240f;

        public RectTransform Root { get; }

        private readonly MafiaApp _app;

        // Header widgets
        private Text _aliveText;
        private Text _phaseText;
        private Image _roleBanner;
        private Text _roleLabel;
        private Text _roleName;
        private Text _roleDesc;

        private RectTransform _content;
        private RectTransform _dayRoot;
        private RectTransform _nightRoot;
        private RectTransform _overRoot;

        private GameSnapshot _snap;
        private bool _isHost;

        private string _selectedVoteId;
        private string _voteContextKey = string.Empty;
        private readonly List<string> _nightSelection = new List<string>();
        private string _nightContextKey = string.Empty;
        private int _checkInPromptedNight;

        public GameView(MafiaApp app, Transform parent)
        {
            _app = app;
            Root = UiKit.NewRect("GameView", parent);
            Root.Fill();
            Build();
            Root.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------
        // Static skeleton: header, role card and the three swap-in panels
        // ------------------------------------------------------------------

        private void Build()
        {
            UiButton leave = UiKit.NewButton(Root, "LeaveButton", "< Leave", ButtonStyle.Secondary, () => _app.AskLeaveRoom(), 38f);
            leave.Rect.TopLeft(44f, 28f, 170f, 76f);

            _aliveText = UiKit.NewText(Root, "AliveText", "3 alive", 38f, Palette.Muted, UiKit.RegularFont, TextAnchor.MiddleRight);
            _aliveText.rectTransform.TopRight(48f, 28f, 260f, 76f);

            Image phaseBar = UiKit.NewRounded(Root, "PhaseBar", Palette.Panel2, false);
            phaseBar.rectTransform.StretchTop(44f, 44f, 122f, 88f);
            _phaseText = UiKit.NewText(phaseBar.transform, "Text", "Day 1  ·  Discussion and vote", 46f, Palette.Gold, UiKit.BoldFont, TextAnchor.MiddleCenter);
            _phaseText.rectTransform.Fill(16f, 0f, 16f, 0f);

            _roleBanner = UiKit.NewRounded(Root, "RoleBanner", Palette.Panel, false);
            _roleBanner.rectTransform.StretchTop(44f, 44f, 228f, 250f);

            _roleLabel = UiKit.NewText(_roleBanner.transform, "RoleLabel", "You are", 36f, Palette.Muted, UiKit.RegularFont, TextAnchor.MiddleCenter);
            _roleLabel.rectTransform.StretchTop(24f, 24f, 16f, 44f);

            _roleName = UiKit.NewText(_roleBanner.transform, "RoleName", "Citizen", 68f, Palette.Text, UiKit.BoldFont, TextAnchor.MiddleCenter);
            _roleName.rectTransform.StretchTop(16f, 16f, 56f, 86f);

            _roleDesc = UiKit.NewText(_roleBanner.transform, "RoleDesc", string.Empty, 32f, Palette.Muted, UiKit.RegularFont, TextAnchor.MiddleCenter, true);
            _roleDesc.rectTransform.StretchTop(30f, 30f, 142f, 98f);
            _roleDesc.lineSpacing = 1.0f;

            _content = UiKit.NewRect("Content", Root);
            _content.StretchBetween(44f, 44f, 494f, 36f);

            _dayRoot = UiKit.NewRect("DayPanel", _content);
            _dayRoot.Fill();
            _nightRoot = UiKit.NewRect("NightPanel", _content);
            _nightRoot.Fill();
            _overRoot = UiKit.NewRect("GameOverPanel", _content);
            _overRoot.Fill();
        }

        public void Show(GameSnapshot snapshot, bool isHost)
        {
            _snap = snapshot;
            _isHost = isHost;
            Root.gameObject.SetActive(true);
            Rebuild();
        }

        public void Hide()
        {
            Root.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------
        // Snapshot rendering
        // ------------------------------------------------------------------

        private void Rebuild()
        {
            if (_snap == null) return;

            UpdateHeader();
            UpdateRoleBanner();

            string phase = _snap.phase ?? "day";
            _dayRoot.gameObject.SetActive(phase == "day");
            _nightRoot.gameObject.SetActive(phase == "night");
            _overRoot.gameObject.SetActive(phase == "gameover");

            if (phase == "day") BuildDay();
            else if (phase == "night") BuildNight();
            else BuildGameOver();

            UpdateNightCheckIn();
        }

        /// <summary>
        /// Citizens get the trust/distrust popup once per night as soon as night falls,
        /// so their phone use looks like the acting roles'. If the night ends while the
        /// popup is still open it closes itself without saving.
        /// </summary>
        private void UpdateNightCheckIn()
        {
            bool citizenNight = _snap.phase == "night" && _snap.youAlive && _snap.youRoleId == RoleCatalog.Citizen.Id;
            if (!citizenNight)
            {
                _checkInPromptedNight = 0;
                _app.CloseNightCheckInIfOpen();
                return;
            }

            bool answered = !string.IsNullOrEmpty(_snap.youTrustId) || !string.IsNullOrEmpty(_snap.youDistrustId);
            if (answered) return;
            if (_checkInPromptedNight == _snap.dayNumber) return;

            _checkInPromptedNight = _snap.dayNumber;
            _app.ShowNightCheckIn(OtherAlivePlayers(), _snap.youTrustId, _snap.youDistrustId);
        }

        private GamePlayerView[] OtherAlivePlayers()
        {
            var list = new List<GamePlayerView>();
            GamePlayerView[] players = _snap.players ?? new GamePlayerView[0];
            foreach (GamePlayerView p in players)
            {
                if (p != null && p.alive && !p.isYou) list.Add(p);
            }
            return list.ToArray();
        }

        private void UpdateHeader()
        {
            _aliveText.text = _snap.aliveCount + " alive";

            switch (_snap.phase)
            {
                case "night":
                    _phaseText.text = "Night " + _snap.dayNumber + "  ·  Night actions";
                    _phaseText.color = Palette.Blue;
                    break;
                case "gameover":
                    _phaseText.text = "Game over";
                    _phaseText.color = Palette.Muted;
                    break;
                case "day":
                default:
                    _phaseText.text = "Day " + _snap.dayNumber + "  ·  Discussion and vote";
                    _phaseText.color = Palette.Gold;
                    break;
            }
        }

        private void UpdateRoleBanner()
        {
            bool alive = _snap.youAlive || _snap.phase == "gameover";
            _roleLabel.text = _snap.youAlive ? "You are" : "Eliminated — you were";
            _roleLabel.color = _snap.youAlive ? Palette.Muted : Palette.Crimson;

            _roleName.text = string.IsNullOrEmpty(_snap.youRoleName) ? "Spectator" : _snap.youRoleName;
            _roleName.color = Palette.Hex(string.IsNullOrEmpty(_snap.youRoleColorHex) ? "#FFFFFF" : _snap.youRoleColorHex);

            _roleDesc.text = alive
                ? _snap.youRoleDescription
                : "You are out of the game. You can watch, but you cannot vote or act.";
        }

        // ------------------------------------------------------------------
        // Day panel
        // ------------------------------------------------------------------

        private void BuildDay()
        {
            UiKit.ClearChildren(_dayRoot);

            // Every living player has a private notebook. Notes arrive at dawn from
            // night roles and the Citizen check-in, and anyone can add trust/distrust
            // notes from the notebook at any time.
            string[] notes = _snap.notes ?? new string[0];
            int shownNotes = Mathf.Min(notes.Length, 2);
            float notesHeight = _snap.youAlive ? 56f + (shownNotes > 0 ? 84f * shownNotes : 44f) : 0f;
            if (_snap.youAlive)
            {
                Image card = UiKit.NewRounded(_dayRoot, "NotebookCard", Palette.Panel, true);
                card.rectTransform.StretchTop(0f, 0f, 0f, notesHeight);
                UiFx.MakeRowClickable(card, () => _app.ShowNotebook(_snap));

                Text label = UiKit.NewText(card.transform, "Label", "Your notes", 34f, Palette.Muted, UiKit.SemiBoldFont, TextAnchor.MiddleLeft);
                label.rectTransform.StretchTop(24f, 24f, 8f, 40f);

                Text seeAll = UiKit.NewText(card.transform, "SeeAll", notes.Length > shownNotes ? "See all " + notes.Length : "Open", 32f, Palette.GreenLight, UiKit.SemiBoldFont, TextAnchor.MiddleRight);
                seeAll.rectTransform.TopRight(24f, 8f, 260f, 40f);

                if (shownNotes == 0)
                {
                    Text empty = UiKit.NewText(card.transform, "Empty", "No notes yet. Open to add one.", 34f, Palette.Muted, UiKit.RegularFont, TextAnchor.MiddleLeft);
                    empty.rectTransform.StretchTop(24f, 24f, 50f, 42f);
                }
                else
                {
                    for (int i = 0; i < shownNotes; i++)
                    {
                        string note = notes[notes.Length - 1 - i];
                        Text line = UiKit.NewText(card.transform, "Note" + i, note, 34f, i == 0 ? Palette.Text : Palette.Muted, i == 0 ? UiKit.MediumFont : UiKit.RegularFont, TextAnchor.UpperLeft, true);
                        line.rectTransform.StretchTop(24f, 24f, 50f + i * 84f, 80f);
                        line.lineSpacing = 1.0f;
                        line.verticalOverflow = VerticalWrapMode.Truncate;
                    }
                }
            }

            float headerTop = notesHeight > 0f ? notesHeight + 12f : 0f;

            if (_snap.youAlive && _snap.youSilenced)
            {
                const float silenceHeight = 100f;
                Image banner = UiKit.NewRounded(_dayRoot, "SilencedBanner", Palette.PurpleDark, false);
                banner.rectTransform.StretchTop(0f, 0f, headerTop, silenceHeight);
                Text bannerText = UiKit.NewText(banner.transform, "Text", "You are silenced today.\nYou cannot talk, but you can still vote.", 34f, Palette.Hex("#D7C8FF"), UiKit.SemiBoldFont, TextAnchor.MiddleCenter, true);
                bannerText.rectTransform.Fill(20f, 0f, 20f, 0f);
                bannerText.lineSpacing = 1.02f;
                headerTop += silenceHeight + 12f;
            }

            Text voteHeader = UiKit.NewText(_dayRoot, "VoteHeader", "Vote to eliminate", 42f, Palette.Text, UiKit.BoldFont, TextAnchor.MiddleLeft);
            voteHeader.rectTransform.StretchTop(4f, 230f, headerTop, 58f);

            if (_snap.canEndDay)
            {
                UiButton endDay = UiKit.NewButton(_dayRoot, "EndDayButton", "END DAY", ButtonStyle.Warn, () => _app.AskEndDay(), 36f);
                endDay.Rect.TopRight(0f, headerTop + 2f, 200f, 56f);
            }

            // Selection tracking: resets when the day or my submitted vote changes.
            string contextKey = "day|" + _snap.dayNumber + "|" + (_snap.youVoteChoice ?? string.Empty);
            if (contextKey != _voteContextKey)
            {
                _voteContextKey = contextKey;
                _selectedVoteId = string.IsNullOrEmpty(_snap.youVoteChoice) || _snap.youVoteChoice == GameConstants.SkipVote ? null : _snap.youVoteChoice;
            }
            if (_selectedVoteId != null && !IsEligibleVoteTarget(_selectedVoteId)) _selectedVoteId = null;

            float listTop = headerTop + 68f;
            float feedBottom = FooterHeight + FeedGap;
            float listBottom = feedBottom + 270f + FeedGap;

            ScrollRect scroll = UiKit.NewScroll(_dayRoot, "VoteScroll", out RectTransform content, 12f, new RectOffset(0, 0, 0, 6));
            scroll.GetComponent<RectTransform>().StretchBetween(0f, 0f, listTop, listBottom);

            GamePlayerView[] players = _snap.players ?? new GamePlayerView[0];
            foreach (GamePlayerView player in players)
            {
                BuildDayRow(content, player);
            }

            // Feed
            var feed = new FeedCard(_dayRoot, "DayFeed");
            feed.Root.StretchBottom(0f, 0f, feedBottom, 270f);
            feed.Set(_snap);

            // Footer
            if (_snap.youAlive)
            {
                bool skipped = _snap.youVoteChoice == GameConstants.SkipVote;
                UiButton skip = UiKit.NewButton(_dayRoot, "SkipButton", skipped ? "SKIPPED" : "SKIP VOTE", ButtonStyle.Secondary, () => _app.SubmitVote(GameConstants.SkipVote), 38f);
                skip.Rect.BottomLeft(0f, 0f, 236f, FooterHeight);
                skip.SetInteractable(!skipped);

                bool alreadySame = _selectedVoteId != null && _selectedVoteId != GameConstants.SkipVote && _selectedVoteId == _snap.youVoteChoice;
                bool canLock = _selectedVoteId != null && _selectedVoteId != GameConstants.SkipVote && !alreadySame && IsEligibleVoteTarget(_selectedVoteId);
                string lockLabel = string.IsNullOrEmpty(_snap.youVoteChoice) ? "LOCK IN VOTE" : "CHANGE VOTE";

                UiButton lockIn = UiKit.NewButton(_dayRoot, "LockVoteButton", lockLabel, ButtonStyle.Primary, () =>
                {
                    if (_selectedVoteId != null) _app.SubmitVote(_selectedVoteId);
                }, 40f);
                lockIn.Rect.anchorMin = new Vector2(0f, 0f);
                lockIn.Rect.anchorMax = new Vector2(1f, 0f);
                lockIn.Rect.pivot = new Vector2(0.5f, 0f);
                lockIn.Rect.offsetMin = new Vector2(250f, 0f);
                lockIn.Rect.offsetMax = new Vector2(0f, FooterHeight);
                lockIn.SetInteractable(canLock);
            }
            else
            {
                Image bar = UiKit.NewRounded(_dayRoot, "OutBar", Palette.Panel2, false);
                bar.rectTransform.StretchBottom(0f, 0f, 0f, FooterHeight);
                Text text = UiKit.NewText(bar.transform, "Text", "You are out — watch the vote", 38f, Palette.Muted, UiKit.RegularFont, TextAnchor.MiddleCenter);
                text.rectTransform.Fill(18f, 0f, 18f, 0f);
            }
        }

        private void BuildDayRow(RectTransform content, GamePlayerView p)
        {
            bool eligible = _snap.youAlive && p.alive && !p.isYou;
            bool selected = eligible && _selectedVoteId == p.id;

            Color rowColor;
            Color nameColor;
            Color subColor;
            Color voteColor;
            if (selected)
            {
                rowColor = Palette.Green;
                nameColor = Palette.Text;
                subColor = Palette.Hex("#DCF0DD");
                voteColor = Palette.Text;
            }
            else if (!p.alive)
            {
                rowColor = Palette.Panel;
                nameColor = Palette.Dim;
                subColor = Palette.Dim;
                voteColor = Palette.Dim;
            }
            else if (p.isMafiaTeammate)
            {
                bool ladyMate = p.roleId == RoleCatalog.Lady.Id;
                if (ladyMate)
                {
                    rowColor = Palette.PurpleDark;
                    nameColor = Palette.Hex("#F1E6FF");
                    subColor = Palette.Hex("#CDB6F5");
                    voteColor = Palette.Hex("#F1E6FF");
                }
                else
                {
                    rowColor = Palette.CrimsonDark;
                    nameColor = Palette.Hex("#FFB4B4");
                    subColor = Palette.Hex("#D99A9A");
                    voteColor = Palette.Hex("#FFB4B4");
                }
            }
            else if (p.silenced)
            {
                rowColor = Palette.PurpleDark;
                nameColor = Palette.Text;
                subColor = Palette.Hex("#D7C8FF");
                voteColor = Palette.Hex("#D7C8FF");
            }
            else
            {
                rowColor = Palette.Panel2;
                nameColor = Palette.Text;
                subColor = Palette.Muted;
                voteColor = Palette.Crimson;
            }

            Image row = UiKit.NewListRow(content, "Player", 112f, rowColor, 10f, eligible);
            if (eligible)
            {
                string targetId = p.id;
                UiFx.MakeRowClickable(row, () =>
                {
                    _selectedVoteId = targetId;
                    Rebuild();
                });
            }

            Text name = UiKit.NewText(row.transform, "Name", p.name, 44f, nameColor, UiKit.BoldFont, TextAnchor.MiddleLeft);
            name.rectTransform.StretchTop(28f, 140f, 10f, 50f);

            var parts = new List<string>();
            if (!p.alive) parts.Add("Out");
            if (p.isYou) parts.Add("You");
            if (p.isHost) parts.Add("Host");
            if (p.isMafiaTeammate) parts.Add(string.IsNullOrEmpty(p.roleName) ? "Mafia" : p.roleName);
            if (p.silenced) parts.Add("Silenced");
            if (_snap.youVoteChoice == p.id) parts.Add("Your vote");
            Text sub = UiKit.NewText(row.transform, "Sub", string.Join("  ·  ", parts.ToArray()), 32f, subColor, UiKit.RegularFont, TextAnchor.MiddleLeft);
            sub.rectTransform.StretchTop(28f, 140f, 62f, 38f);

            if (p.votesReceived > 0)
            {
                string votes = p.votesReceived + (p.votesReceived == 1 ? " vote" : " votes");
                Text voteText = UiKit.NewText(row.transform, "Votes", votes, 36f, voteColor, UiKit.BoldFont, TextAnchor.MiddleRight);
                voteText.rectTransform.TopRight(24f, 0f, 240f, 112f);
            }
        }

        private bool IsEligibleVoteTarget(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            GamePlayerView[] players = _snap.players ?? new GamePlayerView[0];
            foreach (GamePlayerView p in players)
            {
                if (p.id == id) return p.alive && !p.isYou;
            }
            return false;
        }

        // ------------------------------------------------------------------
        // Night panel
        // ------------------------------------------------------------------

        private void BuildNight()
        {
            UiKit.ClearChildren(_nightRoot);

            // The live team board tops the night screen for the bad team (Mafia + Lady).
            float boardTop = 0f;
            if (_snap.youAlive && HasTeamBoard)
            {
                boardTop = BuildTeamBoard(0f) + 12f;
            }

            NightPromptView prompt = _snap.phase == "night" && _snap.youAlive ? _snap.prompt : null;
            if (prompt == null || string.IsNullOrEmpty(prompt.kind))
            {
                BuildNightIdle(boardTop);
                return;
            }

            if (prompt.alreadyActed)
            {
                BuildNightLocked(prompt, boardTop);
                return;
            }

            string contextKey = "night|" + _snap.dayNumber + "|" + prompt.kind;
            if (contextKey != _nightContextKey)
            {
                _nightContextKey = contextKey;
                _nightSelection.Clear();
            }

            // Keep the selection valid if the snapshot changed.
            string[] targetIds = prompt.targetIds ?? new string[0];
            for (int i = _nightSelection.Count - 1; i >= 0; i--)
            {
                if (System.Array.IndexOf(targetIds, _nightSelection[i]) < 0) _nightSelection.RemoveAt(i);
            }
            while (_nightSelection.Count > Mathf.Max(1, prompt.maxTargets)) _nightSelection.RemoveAt(_nightSelection.Count - 1);

            // Prompt header (with the notebook always one tap away).
            Text title = UiKit.NewText(_nightRoot, "PromptTitle", prompt.title, 46f, Palette.Text, UiKit.BoldFont, TextAnchor.MiddleLeft);
            title.rectTransform.StretchTop(0f, 220f, boardTop, 64f);

            UiButton notebook = UiKit.NewButton(_nightRoot, "PromptNotebookButton", "Notebook", ButtonStyle.Secondary, () => _app.ShowNotebook(_snap), 30f);
            notebook.Rect.TopRight(0f, boardTop + 2f, 200f, 56f);

            Text helper = UiKit.NewText(_nightRoot, "PromptHelper", BuildNightHelper(prompt), 36f, prompt.kind == "kill" ? Palette.Crimson : Palette.Muted, UiKit.RegularFont, TextAnchor.UpperLeft, true);
            helper.rectTransform.StretchTop(0f, 0f, boardTop + 66f, 94f);
            helper.lineSpacing = 1.03f;

            // Target list
            ScrollRect scroll = UiKit.NewScroll(_nightRoot, "TargetScroll", out RectTransform content, 12f, new RectOffset(0, 0, 0, 6));
            scroll.GetComponent<RectTransform>().StretchBetween(0f, 0f, boardTop + 166f, 380f);

            if (targetIds.Length == 0)
            {
                Text none = UiKit.NewText(scroll.transform, "NoTargets", "No valid targets tonight.", 40f, Palette.Muted, UiKit.RegularFont, TextAnchor.MiddleCenter);
                none.rectTransform.Fill();
            }
            else
            {
                foreach (string targetId in targetIds)
                {
                    GamePlayerView player = FindPlayer(targetId);
                    if (player == null) continue;
                    BuildNightRow(content, player, prompt);
                }
            }

            // Confirm button
            int count = _nightSelection.Count;
            bool valid = count >= prompt.minTargets && count <= prompt.maxTargets && count > 0;
            ButtonStyle style = prompt.kind == "kill" ? ButtonStyle.Danger : ButtonStyle.Night;
            UiButton confirm = UiKit.NewButton(_nightRoot, "ConfirmButton", prompt.confirmLabel, style, () =>
            {
                if (_nightSelection.Count > 0) _app.SubmitNightAction(_nightSelection.ToArray());
            }, 46f);
            confirm.Rect.StretchBottom(0f, 0f, NightFeedHeight + FeedGap, FooterHeight);
            confirm.SetInteractable(valid);

            // Feed
            var feed = new FeedCard(_nightRoot, "NightFeed");
            feed.Root.StretchBottom(0f, 0f, 0f, NightFeedHeight);
            feed.Set(_snap);
        }

        private bool HasTeamBoard => _snap.teamBoard != null && _snap.teamBoard.rows != null && _snap.teamBoard.rows.Length >= 2;

        private string BuildNightHelper(NightPromptView prompt)
        {
            if (prompt.kind == "kill")
            {
                string[] teammates = _snap.teammateIds ?? new string[0];
                var names = new List<string>();
                foreach (string id in teammates)
                {
                    GamePlayerView mate = FindPlayer(id);
                    if (mate != null && mate.alive) names.Add(mate.name);
                }
                if (names.Count == 0) return "You are the only Mafia. Choose your target carefully.";
                string joined = string.Join(", ", names.ToArray());
                return HasTeamBoard
                    ? "Your team: " + joined + ". Picks show live on the board — a split vote kills nobody."
                    : "Your team: " + joined + ". Agree on one target — a split vote kills nobody.";
            }
            if (prompt.kind == "investigate")
            {
                return "Pick one player. The answer appears in your notes at dawn.";
            }
            if (prompt.kind == "protect")
            {
                return "Pick a player to protect. You cannot protect yourself two nights in a row.";
            }
            if (prompt.kind == "compare")
            {
                return "Pick two players. At dawn you will learn whether they are on the same team.";
            }
            if (prompt.kind == "silence")
            {
                return HasTeamBoard
                    ? "Pick one player. Your pick shows live on the team board."
                    : "Pick one player. They cannot talk during the next day.";
            }
            return prompt.maxTargets > 1 ? "Choose up to " + prompt.maxTargets + " players." : "Choose one player.";
        }

        private void BuildNightRow(RectTransform content, GamePlayerView p, NightPromptView prompt)
        {
            bool selected = _nightSelection.Contains(p.id);

            Color rowColor = selected ? Palette.Green : Palette.Panel2;
            Color nameColor = selected ? Palette.Text : Palette.Text;
            Color pickColor = selected ? Palette.Text : Palette.Muted;

            Image row = UiKit.NewListRow(content, "Target", 100f, rowColor, 10f, true);
            string targetId = p.id;
            UiFx.MakeRowClickable(row, () =>
            {
                if (_nightSelection.Contains(targetId))
                {
                    _nightSelection.Remove(targetId);
                }
                else if (prompt.maxTargets <= 1)
                {
                    _nightSelection.Clear();
                    _nightSelection.Add(targetId);
                }
                else if (_nightSelection.Count < prompt.maxTargets)
                {
                    _nightSelection.Add(targetId);
                }
                Rebuild();
                // Bad-team picks are also shared as tentative drafts for the live team board.
                if (_snap != null && HasTeamBoard) _app.SubmitNightDraft(_nightSelection.ToArray());
            });

            Text name = UiKit.NewText(row.transform, "Name", p.name, 44f, nameColor, UiKit.BoldFont, TextAnchor.MiddleLeft);
            name.rectTransform.StretchTop(28f, 230f, 0f, 100f);

            Text pick = UiKit.NewText(row.transform, "Pick", selected ? "SELECTED" : "PICK", 36f, pickColor, UiKit.BoldFont, TextAnchor.MiddleRight);
            pick.rectTransform.TopRight(24f, 0f, 190f, 100f);
        }

        /// <summary>
        /// Live bad-team board: every living, connected Mafia-side member's tentative pick
        /// or locked-in target. Only present in snapshots built for those players.
        /// </summary>
        private float BuildTeamBoard(float top)
        {
            TeamBoardRowView[] rows = _snap.teamBoard.rows;
            int visibleRows = Mathf.Min(rows.Length, 4);
            const float rowHeight = 72f;
            const float rowGap = 8f;
            float boardHeight = 10f + 44f + 8f + visibleRows * rowHeight + (visibleRows - 1) * rowGap + 12f;

            Image card = UiKit.NewRounded(_nightRoot, "TeamBoard", Palette.Panel, false);
            card.rectTransform.StretchTop(0f, 0f, top, boardHeight);

            Text label = UiKit.NewText(card.transform, "Label", "Team board", 34f, Palette.Muted, UiKit.SemiBoldFont, TextAnchor.MiddleLeft);
            label.rectTransform.StretchTop(22f, 300f, 8f, 44f);

            Text hint = UiKit.NewText(card.transform, "Hint", "Picks update live", 28f, Palette.Dim, UiKit.RegularFont, TextAnchor.MiddleRight);
            hint.rectTransform.TopRight(22f, 8f, 340f, 44f);

            ScrollRect scroll = UiKit.NewScroll(card.transform, "BoardScroll", out RectTransform content, rowGap, new RectOffset(0, 0, 0, 0));
            scroll.GetComponent<RectTransform>().StretchBetween(20f, 20f, 62f, 12f);

            foreach (TeamBoardRowView row in rows)
            {
                if (row == null) continue;
                bool isYou = row.playerId == _snap.youId;
                Image bg = UiKit.NewListRow(content, "Row", rowHeight, isYou ? Palette.Panel3 : Palette.Panel2, 10f, false);

                Text name = UiKit.NewText(bg.transform, "Name", row.name, 36f, Palette.Text, UiKit.BoldFont, TextAnchor.MiddleLeft);
                name.rectTransform.StretchTop(20f, 450f, 4f, 36f);

                string subText = row.roleName ?? string.Empty;
                if (isYou) subText = string.IsNullOrEmpty(subText) ? "You" : subText + "  ·  You";
                Color subColor = string.IsNullOrEmpty(row.roleColorHex) ? Palette.Muted : Palette.Hex(row.roleColorHex);
                Text sub = UiKit.NewText(bg.transform, "Role", subText, 28f, subColor, UiKit.RegularFont, TextAnchor.MiddleLeft);
                sub.rectTransform.StretchTop(20f, 450f, 38f, 28f);

                bool hasDraft = !row.lockedIn && row.targetIds != null && row.targetIds.Length > 0;
                string pickText;
                string statusText;
                Color statusColor;
                if (row.lockedIn)
                {
                    pickText = NamesOf(row.targetIds, "Locked in");
                    statusText = "LOCKED IN";
                    statusColor = Palette.GreenLight;
                }
                else if (hasDraft)
                {
                    pickText = NamesOf(row.targetIds, "Choosing…");
                    statusText = "Choosing…";
                    statusColor = Palette.Gold;
                }
                else
                {
                    pickText = "No pick yet";
                    statusText = string.Empty;
                    statusColor = Palette.Dim;
                }

                Text pick = UiKit.NewText(bg.transform, "Pick", pickText, 34f, row.lockedIn || hasDraft ? Palette.Text : Palette.Muted, UiKit.SemiBoldFont, TextAnchor.MiddleRight);
                pick.rectTransform.TopRight(20f, 4f, 450f, 36f);
                if (!string.IsNullOrEmpty(statusText))
                {
                    Text status = UiKit.NewText(bg.transform, "Status", statusText, 26f, statusColor, UiKit.BoldFont, TextAnchor.MiddleRight);
                    status.rectTransform.TopRight(20f, 39f, 450f, 28f);
                }
            }

            return boardHeight;
        }

        private void BuildNightIdle(float top)
        {
            bool dead = !_snap.youAlive;
            if (!dead && _snap.youRoleId == RoleCatalog.Citizen.Id)
            {
                // A living Citizen has no night action: show their check-in summary while
                // the popup asks who they trust and who they don't.
                BuildCitizenWaitCard(top);
                var citizenFeed = new FeedCard(_nightRoot, "NightIdleFeed");
                citizenFeed.Root.StretchBetween(0f, 0f, top + 482f, 0f);
                citizenFeed.Set(_snap);
                return;
            }

            float cardHeight = dead ? 360f : 420f;
            Image card = UiKit.NewRounded(_nightRoot, "NightCard", Palette.Panel, false);
            card.rectTransform.StretchTop(0f, 0f, top, cardHeight);

            string titleText = dead ? "You are out" : "Night falls";
            Text big = UiKit.NewText(card.transform, "Big", titleText, 64f, Palette.Muted, UiKit.BoldFont, TextAnchor.MiddleCenter);
            big.rectTransform.StretchTop(30f, 30f, 36f, 90f);

            string bodyString = dead
                ? "You are out of the game.\nSit tight and watch the town wake up."
                : "Sit tight and wait for the night to play out.";
            Text bodyText = UiKit.NewText(card.transform, "Body", bodyString, 38f, Palette.Muted, UiKit.RegularFont, TextAnchor.MiddleCenter, true);
            bodyText.rectTransform.StretchTop(40f, 40f, 142f, 120f);
            bodyText.lineSpacing = 1.2f;

            float tipTop = 274f;
            if (!dead)
            {
                UiButton notebook = UiKit.NewButton(card.transform, "NotebookButton", "NOTEBOOK", ButtonStyle.Secondary, () => _app.ShowNotebook(_snap), 38f);
                notebook.Rect.StretchTop(80f, 80f, 240f, 96f);
                tipTop = 350f;
            }

            Text tip = UiKit.NewText(card.transform, "Tip", "The night ends once every acting role has chosen.", 34f, Palette.Dim, UiKit.RegularFont, TextAnchor.MiddleCenter, true);
            tip.rectTransform.StretchTop(44f, 44f, tipTop, 44f);

            var feed = new FeedCard(_nightRoot, "NightIdleFeed");
            feed.Root.StretchBetween(0f, 0f, top + cardHeight + 16f, 0f);
            feed.Set(_snap);
        }

        private void BuildNightLocked(NightPromptView prompt, float top)
        {
            Image card = UiKit.NewRounded(_nightRoot, "LockedCard", Palette.Panel, false);
            card.rectTransform.StretchTop(0f, 0f, top, 232f);

            Text title = UiKit.NewText(card.transform, "Title", "Action locked in", 52f, Palette.Text, UiKit.BoldFont, TextAnchor.MiddleCenter);
            title.rectTransform.StretchTop(24f, 24f, 14f, 64f);

            UiButton notebook = UiKit.NewButton(card.transform, "NotebookButton", "Notebook", ButtonStyle.Secondary, () => _app.ShowNotebook(_snap), 30f);
            notebook.Rect.TopRight(24f, 22f, 200f, 56f);

            string names = NamesOf(prompt.submittedTargetIds, null);
            string chosen = names != null ? "You chose: " + names : "Your choice is locked in.";
            Text chosenText = UiKit.NewText(card.transform, "Chosen", chosen, 38f, Palette.Text, UiKit.SemiBoldFont, TextAnchor.MiddleCenter, true);
            chosenText.rectTransform.StretchTop(32f, 32f, 80f, 54f);

            Text waiting = UiKit.NewText(card.transform, "Waiting", "Waiting for the others…", 34f, Palette.Muted, UiKit.RegularFont, TextAnchor.MiddleCenter);
            waiting.rectTransform.StretchTop(36f, 36f, 134f, 44f);

            Text note = UiKit.NewText(card.transform, "Note", "The night ends once every acting role has chosen.", 30f, Palette.Dim, UiKit.RegularFont, TextAnchor.MiddleCenter, true);
            note.rectTransform.StretchTop(36f, 36f, 178f, 44f);

            // Bad-team members keep watching the live board above this card.
            var feed = new FeedCard(_nightRoot, "NightLockedFeed");
            feed.Root.StretchBetween(0f, 0f, top + 232f + 14f, 0f);
            feed.Set(_snap);
        }

        /// <summary>
        /// Night screen for Citizens: a summary of their trust/distrust check-in plus
        /// buttons to change the answer or open their notebook. Their night check-in
        /// popup opens automatically when night falls and is purely optional.
        /// </summary>
        private void BuildCitizenWaitCard(float top)
        {
            const float cardHeight = 470f;
            Image card = UiKit.NewRounded(_nightRoot, "NightCard", Palette.Panel, false);
            card.rectTransform.StretchTop(0f, 0f, top, cardHeight);

            Text title = UiKit.NewText(card.transform, "Title", "While you wait", 54f, Palette.Text, UiKit.BoldFont, TextAnchor.MiddleCenter);
            title.rectTransform.StretchTop(28f, 28f, 24f, 70f);

            Text question = UiKit.NewText(card.transform, "Question", "Who do you trust? Who don't you trust?", 36f, Palette.Muted, UiKit.RegularFont, TextAnchor.MiddleCenter);
            question.rectTransform.StretchTop(28f, 28f, 98f, 48f);

            GamePlayerView trusted = string.IsNullOrEmpty(_snap.youTrustId) ? null : FindPlayer(_snap.youTrustId);
            string trustText = trusted != null ? "You trust " + trusted.name + "." : "You haven't picked who you trust.";
            Text trustLine = UiKit.NewText(card.transform, "TrustLine", trustText, 38f, trusted != null ? Palette.GreenLight : Palette.Dim, trusted != null ? UiKit.SemiBoldFont : UiKit.RegularFont, TextAnchor.MiddleLeft);
            trustLine.rectTransform.StretchTop(44f, 44f, 162f, 50f);

            GamePlayerView distrusted = string.IsNullOrEmpty(_snap.youDistrustId) ? null : FindPlayer(_snap.youDistrustId);
            string distrustText = distrusted != null ? "You don't trust " + distrusted.name + "." : "You haven't picked who you don't trust.";
            Text distrustLine = UiKit.NewText(card.transform, "DistrustLine", distrustText, 38f, distrusted != null ? Palette.Crimson : Palette.Dim, distrusted != null ? UiKit.SemiBoldFont : UiKit.RegularFont, TextAnchor.MiddleLeft);
            distrustLine.rectTransform.StretchTop(44f, 44f, 214f, 50f);

            bool any = trusted != null || distrusted != null;
            UiButton answer = UiKit.NewButton(card.transform, "AnswerButton", any ? "CHANGE ANSWER" : "ANSWER QUESTION", ButtonStyle.Primary, () =>
            {
                _app.ShowNightCheckIn(OtherAlivePlayers(), _snap.youTrustId, _snap.youDistrustId);
            }, 40f);
            answer.Rect.StretchTop(40f, 330f, 300f, 104f);

            UiButton notebook = UiKit.NewButton(card.transform, "NotebookButton", "NOTEBOOK", ButtonStyle.Secondary, () => _app.ShowNotebook(_snap), 36f);
            notebook.Rect.StretchTop(678f, 40f, 300f, 104f);

            Text hint = UiKit.NewText(card.transform, "Hint", "Optional. Your answers become private notes at dawn.", 30f, Palette.Dim, UiKit.RegularFont, TextAnchor.MiddleCenter);
            hint.rectTransform.StretchTop(32f, 32f, 416f, 42f);
        }

        private string NamesOf(string[] ids, string fallback)
        {
            if (ids == null || ids.Length == 0) return fallback;
            var names = new List<string>();
            foreach (string id in ids)
            {
                GamePlayerView p = FindPlayer(id);
                if (p != null) names.Add(p.name);
            }
            return names.Count > 0 ? string.Join(", ", names.ToArray()) : fallback;
        }

        // ------------------------------------------------------------------
        // Game over panel
        // ------------------------------------------------------------------

        private void BuildGameOver()
        {
            UiKit.ClearChildren(_overRoot);

            GameOverView over = _snap.gameOver;
            bool mafiaWon = over != null && over.winner == "mafia";

            string winnerTitle = over != null && !string.IsNullOrEmpty(over.title) ? over.title : "GAME OVER";
            Text title = UiKit.NewText(_overRoot, "Winner", winnerTitle, 96f, mafiaWon ? Palette.Crimson : Palette.Green, UiKit.BoldFont, TextAnchor.MiddleCenter);
            title.rectTransform.StretchTop(0f, 0f, 0f, 120f);

            Text subtitle = UiKit.NewText(_overRoot, "Subtitle", over?.subtitle ?? string.Empty, 38f, Palette.Muted, UiKit.RegularFont, TextAnchor.MiddleCenter, true);
            subtitle.rectTransform.StretchTop(24f, 24f, 126f, 90f);
            subtitle.lineSpacing = 1.08f;

            Text label = UiKit.NewText(_overRoot, "RevealLabel", "Roles", 42f, Palette.Text, UiKit.BoldFont, TextAnchor.MiddleLeft);
            label.rectTransform.StretchTop(4f, 4f, 228f, 52f);

            ScrollRect scroll = UiKit.NewScroll(_overRoot, "RevealScroll", out RectTransform content, 10f, new RectOffset(0, 0, 0, 6));
            scroll.GetComponent<RectTransform>().StretchBetween(0f, 0f, 290f, 160f);

            GameRevealView[] reveals = over?.reveals ?? new GameRevealView[0];
            foreach (GameRevealView reveal in reveals)
            {
                Image row = UiKit.NewListRow(content, "Reveal", 104f, reveal.alive ? Palette.Panel2 : Palette.Panel, 10f, false);

                Text name = UiKit.NewText(row.transform, "Name", reveal.name, 42f, reveal.alive ? Palette.Text : Palette.Muted, UiKit.BoldFont, TextAnchor.MiddleLeft);
                name.rectTransform.StretchTop(28f, 250f, 6f, 48f);

                string subText = (reveal.alive ? "Survived" : "Eliminated") + (reveal.isYou ? "  ·  You" : string.Empty);
                Text sub = UiKit.NewText(row.transform, "Sub", subText, 32f, reveal.isYou ? Palette.GreenLight : Palette.Dim, UiKit.RegularFont, TextAnchor.MiddleLeft);
                sub.rectTransform.StretchTop(28f, 250f, 54f, 40f);

                bool revealMafia = reveal.team == "Mafia";
                Text role = UiKit.NewText(row.transform, "Role", reveal.roleName, 42f, Palette.Hex(string.IsNullOrEmpty(reveal.roleColorHex) ? "#FFFFFF" : reveal.roleColorHex), UiKit.BoldFont, TextAnchor.MiddleRight);
                role.rectTransform.TopRight(24f, 6f, 232f, 48f);

                Text team = UiKit.NewText(row.transform, "Team", reveal.team ?? "Town", 30f, revealMafia ? Palette.Crimson : (reveal.team == "Neutral" ? Palette.Gold : Palette.GreenLight), UiKit.RegularFont, TextAnchor.MiddleRight);
                team.rectTransform.TopRight(24f, 54f, 232f, 38f);
            }

            if (_isHost)
            {
                UiButton back = UiKit.NewButton(_overRoot, "ReturnToLobbyButton", "RETURN TO LOBBY", ButtonStyle.Primary, () => _app.HostReturnToLobby(), 48f);
                back.Rect.StretchBottom(0f, 0f, 0f, FooterHeight);
            }
            else
            {
                Image bar = UiKit.NewRounded(_overRoot, "WaitingBar", Palette.Panel2, false);
                bar.rectTransform.StretchBottom(0f, 0f, 0f, FooterHeight);
                Text text = UiKit.NewText(bar.transform, "Text", "Waiting for the host to return everyone…", 38f, Palette.Muted, UiKit.RegularFont, TextAnchor.MiddleCenter);
                text.rectTransform.Fill(16f, 0f, 16f, 0f);
            }
        }

        private GamePlayerView FindPlayer(string id)
        {
            if (_snap == null || _snap.players == null || string.IsNullOrEmpty(id)) return null;
            foreach (GamePlayerView p in _snap.players)
            {
                if (p.id == id) return p;
            }
            return null;
        }
    }
}
