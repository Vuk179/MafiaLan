using System;
using Mafia.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Mafia.App
{
    /// <summary>Builds and manages the single modal dialog currently on screen.</summary>
    public sealed class ModalLayer
    {
        public RectTransform Root { get; }

        public const string NightCheckInModalName = "NightCheckInModal";
        public const string NotebookModalName = "NotebookModal";

        private readonly RectTransform _root;
        private GameObject _current;
        private string _currentName;

        private string[] _notebookNotes = new string[0];
        private GamePlayerView[] _notebookOthers = new GamePlayerView[0];
        private Action<bool, string> _notebookOnAdd;
        private bool _notebookPicking;
        private bool _notebookPickTrust;

        private GamePlayerView[] _checkInOthers = new GamePlayerView[0];
        private string _checkInTrust;
        private string _checkInDistrust;
        private Action<string, string> _checkInOnSave;

        public bool IsOpen => _current != null;

        public ModalLayer(Transform parent)
        {
            _root = UiKit.NewRect("ModalLayer", parent);
            _root.Fill();
            Root = _root;
        }

        public void Close()
        {
            if (_current == null) return;
            _current.SetActive(false);
            UnityEngine.Object.Destroy(_current);
            _current = null;
            _currentName = null;
        }

        public bool IsOpenNamed(string name)
        {
            return _current != null && _currentName == name;
        }

        public void CloseIfNamed(string name)
        {
            if (IsOpenNamed(name)) Close();
        }

        // ------------------------------------------------------------------
        // Confirm / message dialogs
        // ------------------------------------------------------------------

        public void ShowConfirm(string title, string message, string confirmLabel, bool danger, Action onConfirm)
        {
            float panelW = PanelWidth();
            const float panelH = 536f;
            RectTransform panel = CreateModal("ConfirmModal", panelW, panelH);

            Text titleText = UiKit.NewText(panel, "Title", title, 60f, Palette.Text, UiKit.BoldFont, TextAnchor.MiddleCenter);
            titleText.rectTransform.StretchTop(32f, 32f, 40f, 84f);

            Text body = UiKit.NewText(panel, "Message", message, 40f, Palette.Muted, UiKit.RegularFont, TextAnchor.UpperCenter, true);
            body.rectTransform.StretchTop(40f, 40f, 136f, 214f);
            body.lineSpacing = 1.15f;

            float inner = panelW - 72f;
            float cancelW = (inner - 16f) * 0.42f;
            UiButton cancel = UiKit.NewButton(panel, "CancelButton", "CANCEL", ButtonStyle.Secondary, Close, 44f);
            cancel.Rect.TopLeft(36f, 384f, cancelW, 112f);

            UiButton confirm = UiKit.NewButton(panel, "ConfirmButton", confirmLabel, danger ? ButtonStyle.Danger : ButtonStyle.Primary, () =>
            {
                Close();
                onConfirm?.Invoke();
            }, 44f);
            confirm.Rect.TopLeft(36f + cancelW + 16f, 384f, inner - cancelW - 16f, 112f);
        }

        public void ShowMessage(string title, string message, string buttonLabel = "OK", Action onClose = null)
        {
            float panelW = PanelWidth();
            const float panelH = 480f;
            RectTransform panel = CreateModal("MessageModal", panelW, panelH);

            Text titleText = UiKit.NewText(panel, "Title", title, 60f, Palette.Text, UiKit.BoldFont, TextAnchor.MiddleCenter);
            titleText.rectTransform.StretchTop(32f, 32f, 40f, 84f);

            Text body = UiKit.NewText(panel, "Message", message, 40f, Palette.Muted, UiKit.RegularFont, TextAnchor.UpperCenter, true);
            body.rectTransform.StretchTop(40f, 40f, 136f, 182f);
            body.lineSpacing = 1.15f;

            UiButton ok = UiKit.NewButton(panel, "OkButton", buttonLabel, ButtonStyle.Primary, () =>
            {
                Close();
                onClose?.Invoke();
            }, 44f);
            ok.Rect.TopLeft(36f, 336f, panelW - 72f, 112f);
        }

        // ------------------------------------------------------------------
        // Private notebook
        // ------------------------------------------------------------------

        public void ShowNotebook(string[] notes, GamePlayerView[] others, Action<bool, string> onAdd)
        {
            _notebookNotes = notes ?? new string[0];
            _notebookOthers = others ?? new GamePlayerView[0];
            _notebookOnAdd = onAdd;
            _notebookPicking = false;
            RenderNotebookMain();
        }

        /// <summary>Refreshes an open notebook after a new snapshot arrives (ignored while picking a player).</summary>
        public void UpdateNotebook(string[] notes, GamePlayerView[] others)
        {
            if (!IsOpenNamed(NotebookModalName) || _notebookPicking) return;
            notes = notes ?? new string[0];
            others = others ?? new GamePlayerView[0];
            if (SameNotes(notes) && SameOthers(others)) return;
            _notebookNotes = notes;
            _notebookOthers = others;
            RenderNotebookMain();
        }

        private bool SameNotes(string[] notes)
        {
            if (notes.Length != _notebookNotes.Length) return false;
            for (int i = 0; i < notes.Length; i++)
            {
                if (notes[i] != _notebookNotes[i]) return false;
            }
            return true;
        }

        private bool SameOthers(GamePlayerView[] others)
        {
            if (others.Length != _notebookOthers.Length) return false;
            for (int i = 0; i < others.Length; i++)
            {
                GamePlayerView a = others[i];
                GamePlayerView b = _notebookOthers[i];
                if (a == null || b == null)
                {
                    if (a != b) return false;
                    continue;
                }
                if (a.id != b.id || a.name != b.name || a.alive != b.alive) return false;
            }
            return true;
        }

        private void RenderNotebookMain()
        {
            float panelW = Mathf.Min(PanelWidth() + 60f, 960f);
            const float panelH = 1320f;
            RectTransform panel = CreateModal(NotebookModalName, panelW, panelH);

            Text title = UiKit.NewText(panel, "Title", "Your notebook", 60f, Palette.Text, UiKit.BoldFont, TextAnchor.MiddleCenter);
            title.rectTransform.StretchTop(36f, 36f, 34f, 82f);

            Text subtitle = UiKit.NewText(panel, "Subtitle", "Only you can see these notes.", 36f, Palette.Muted, UiKit.RegularFont, TextAnchor.MiddleCenter);
            subtitle.rectTransform.StretchTop(36f, 36f, 118f, 46f);

            ScrollRect scroll = UiFx.NewAutoScroll(panel, "NotesScroll", out RectTransform content, 14f, new RectOffset(20, 20, 12, 12));
            scroll.GetComponent<RectTransform>().StretchBetween(32f, 32f, 184f, 300f);

            if (_notebookNotes.Length == 0)
            {
                Text empty = UiKit.NewText(content, "Empty", "No notes yet. Tap I trust or I don't trust to add one.", 36f, Palette.Muted, UiKit.RegularFont, TextAnchor.UpperLeft, true);
                empty.lineSpacing = 1.05f;
            }
            else
            {
                for (int i = _notebookNotes.Length - 1; i >= 0; i--)
                {
                    bool newest = i == _notebookNotes.Length - 1;
                    Text line = UiKit.NewText(
                        content,
                        "Note",
                        _notebookNotes[i],
                        36f,
                        newest ? Palette.Text : Palette.Muted,
                        newest ? UiKit.SemiBoldFont : UiKit.RegularFont,
                        TextAnchor.UpperLeft,
                        true);
                    line.lineSpacing = 1.04f;
                }
            }

            float inner = panelW - 64f;
            float half = (inner - 16f) * 0.5f;
            float pickTop = panelH - 28f - 108f - 12f - 104f;

            UiButton trust = UiKit.NewButton(panel, "NotebookTrustButton", "I TRUST…", ButtonStyle.Primary, () =>
            {
                _notebookPicking = true;
                _notebookPickTrust = true;
                RenderNotebookPicker();
            }, 42f);
            trust.Rect.TopLeft(32f, pickTop, half, 104f);

            UiButton distrust = UiKit.NewButton(panel, "NotebookDistrustButton", "I DON'T TRUST…", ButtonStyle.Danger, () =>
            {
                _notebookPicking = true;
                _notebookPickTrust = false;
                RenderNotebookPicker();
            }, 42f);
            distrust.Rect.TopLeft(32f + half + 16f, pickTop, inner - half - 16f, 104f);

            UiButton close = UiKit.NewButton(panel, "CloseButton", "CLOSE", ButtonStyle.Secondary, Close, 44f);
            close.Rect.StretchBottom(32f, 32f, 28f, 108f);
        }

        private void RenderNotebookPicker()
        {
            float panelW = Mathf.Min(PanelWidth() + 60f, 960f);
            const float panelH = 1260f;
            RectTransform panel = CreateModal(NotebookModalName, panelW, panelH);
            bool trust = _notebookPickTrust;

            Text title = UiKit.NewText(panel, "Title", trust ? "Who do you trust?" : "Who don't you trust?", 56f, Palette.Text, UiKit.BoldFont, TextAnchor.MiddleCenter);
            title.rectTransform.StretchTop(36f, 36f, 32f, 78f);

            Text subtitle = UiKit.NewText(panel, "Subtitle", "Tap a player to add this to your notebook. Only you will see it.", 34f, Palette.Muted, UiKit.RegularFont, TextAnchor.UpperCenter, true);
            subtitle.rectTransform.StretchTop(40f, 40f, 112f, 82f);
            subtitle.lineSpacing = 1.04f;

            ScrollRect scroll = UiKit.NewScroll(panel, "NotebookPickScroll", out RectTransform content, 12f, new RectOffset(0, 0, 0, 6));
            scroll.GetComponent<RectTransform>().StretchBetween(32f, 32f, 210f, 160f);

            int shown = 0;
            foreach (GamePlayerView p in _notebookOthers)
            {
                if (p == null || !p.alive || p.isYou) continue;
                shown++;
                string id = p.id;

                Image row = UiKit.NewListRow(content, "NotebookPickRow", 100f, Palette.Panel2, 10f, true);
                UiFx.MakeRowClickable(row, () =>
                {
                    Action<bool, string> onAdd = _notebookOnAdd;
                    bool pickedTrust = _notebookPickTrust;
                    _notebookPicking = false;
                    onAdd?.Invoke(pickedTrust, id);
                    // Show the notebook again right away; the new note arrives with the next snapshot.
                    if (IsOpenNamed(NotebookModalName)) RenderNotebookMain();
                });

                Text name = UiKit.NewText(row.transform, "Name", p.name, 40f, Palette.Text, UiKit.BoldFont, TextAnchor.MiddleLeft);
                name.rectTransform.StretchTop(24f, 240f, 0f, 100f);

                Text tag = UiKit.NewText(row.transform, "Tag", trust ? "TRUST" : "DON'T TRUST", 30f, trust ? Palette.GreenLight : Palette.Crimson, UiKit.BoldFont, TextAnchor.MiddleRight);
                tag.rectTransform.TopRight(24f, 0f, 220f, 100f);
            }

            if (shown == 0)
            {
                Text empty = UiKit.NewText(content, "Empty", "No one else is left to choose.", 36f, Palette.Muted, UiKit.RegularFont, TextAnchor.MiddleCenter);
                empty.rectTransform.sizeDelta = new Vector2(0f, 80f);
            }

            UiButton back = UiKit.NewButton(panel, "BackButton", "BACK", ButtonStyle.Secondary, () =>
            {
                _notebookPicking = false;
                RenderNotebookMain();
            }, 44f);
            back.Rect.StretchBottom(32f, 32f, 28f, 108f);
        }

        // ------------------------------------------------------------------
        // Citizen night check-in (trust / don't trust)
        // ------------------------------------------------------------------

        public void ShowNightCheckIn(GamePlayerView[] others, string trustId, string distrustId, Action<string, string> onSave)
        {
            _checkInOthers = others ?? new GamePlayerView[0];
            _checkInTrust = string.IsNullOrEmpty(trustId) ? null : trustId;
            _checkInDistrust = string.IsNullOrEmpty(distrustId) ? null : distrustId;
            _checkInOnSave = onSave;
            RenderNightCheckIn();
        }

        private void RenderNightCheckIn()
        {
            float panelW = Mathf.Min(PanelWidth() + 60f, 960f);
            const float panelH = 1380f;
            RectTransform panel = CreateModal(NightCheckInModalName, panelW, panelH);

            Text title = UiKit.NewText(panel, "Title", "Who do you trust?", 56f, Palette.Text, UiKit.BoldFont, TextAnchor.MiddleCenter);
            title.rectTransform.StretchTop(36f, 36f, 34f, 78f);

            Text subtitle = UiKit.NewText(panel, "Subtitle", "Pick one player you trust and one you don't. Optional — only you will see this.", 34f, Palette.Muted, UiKit.RegularFont, TextAnchor.UpperCenter, true);
            subtitle.rectTransform.StretchTop(40f, 40f, 116f, 86f);
            subtitle.lineSpacing = 1.04f;

            if (_checkInOthers.Length == 0)
            {
                Text empty = UiKit.NewText(panel, "Empty", "No one else is left to choose.", 38f, Palette.Muted, UiKit.RegularFont, TextAnchor.MiddleCenter);
                empty.rectTransform.StretchTop(40f, 40f, 330f, 60f);
            }
            else
            {
                ScrollRect scroll = UiKit.NewScroll(panel, "CheckInScroll", out RectTransform content, 10f, new RectOffset(0, 0, 0, 6));
                scroll.GetComponent<RectTransform>().StretchBetween(32f, 32f, 216f, 172f);

                foreach (GamePlayerView p in _checkInOthers)
                {
                    if (p == null || !p.alive || p.isYou) continue;
                    string id = p.id;
                    bool trust = _checkInTrust == id;
                    bool distrust = _checkInDistrust == id;

                    Color rowColor = trust ? Palette.GreenDark : distrust ? Palette.CrimsonDark : Palette.Panel2;
                    Image row = UiKit.NewListRow(content, "CheckInRow", 104f, rowColor, 10f, false);

                    Text name = UiKit.NewText(row.transform, "Name", p.name, 38f, Palette.Text, UiKit.BoldFont, TextAnchor.MiddleLeft);
                    name.rectTransform.StretchTop(24f, 420f, 0f, 104f);

                    UiButton trustButton = UiKit.NewButton(row.transform, "TrustButton", "TRUST", ButtonStyle.Secondary, () =>
                    {
                        if (_checkInTrust == id)
                        {
                            _checkInTrust = null;
                        }
                        else
                        {
                            _checkInTrust = id;
                            if (_checkInDistrust == id) _checkInDistrust = null;
                        }
                        RenderNightCheckIn();
                    }, 26f);
                    trustButton.Rect.TopRight(244f, 24f, 150f, 56f);
                    trustButton.SetColors(trust ? Palette.Green : Palette.Panel3, trust ? Palette.Text : Palette.Muted);

                    UiButton distrustButton = UiKit.NewButton(row.transform, "DistrustButton", "DON'T TRUST", ButtonStyle.Secondary, () =>
                    {
                        if (_checkInDistrust == id)
                        {
                            _checkInDistrust = null;
                        }
                        else
                        {
                            _checkInDistrust = id;
                            if (_checkInTrust == id) _checkInTrust = null;
                        }
                        RenderNightCheckIn();
                    }, 26f);
                    distrustButton.Rect.TopRight(14f, 24f, 220f, 56f);
                    distrustButton.SetColors(distrust ? Palette.DangerBg : Palette.Panel3, distrust ? Palette.Text : Palette.Muted);
                }
            }

            float inner = panelW - 64f;
            float skipW = (inner - 16f) * 0.36f;
            UiButton skip = UiKit.NewButton(panel, "SkipButton", "SKIP", ButtonStyle.Secondary, Close, 44f);
            skip.Rect.TopLeft(32f, panelH - 36f - 112f, skipW, 112f);

            UiButton save = UiKit.NewButton(panel, "SaveButton", "SAVE", ButtonStyle.Primary, () =>
            {
                string trust = _checkInTrust ?? string.Empty;
                string distrust = _checkInDistrust ?? string.Empty;
                Action<string, string> callback = _checkInOnSave;
                Close();
                callback?.Invoke(trust, distrust);
            }, 44f);
            save.Rect.TopLeft(32f + skipW + 16f, panelH - 36f - 112f, inner - skipW - 16f, 112f);
        }

        // ------------------------------------------------------------------
        // Settings editor (host only)
        // ------------------------------------------------------------------

        public void ShowSettings(GameSettings current, int maxMafiaLimit, Action<GameSettings> onSave)
        {
            current = current ?? new GameSettings();
            int maxMafia = Mathf.Max(1, maxMafiaLimit);

            float panelW = Mathf.Min(PanelWidth() + 60f, 960f);
            float rowW = panelW - 64f;
            const float rowH = 132f;
            const float rowGap = 12f;
            const float rowsTop = 170f;
            const float footerH = 112f;
            const int rowCount = 6;
            float footerTop = rowsTop + rowCount * rowH + (rowCount - 1) * rowGap + 22f;
            float panelH = footerTop + footerH + 40f;

            RectTransform panel = CreateModal("SettingsModal", panelW, panelH);

            Text title = UiKit.NewText(panel, "Title", "Game settings", 60f, Palette.Text, UiKit.BoldFont, TextAnchor.MiddleCenter);
            title.rectTransform.StretchTop(36f, 36f, 34f, 82f);

            Text subtitle = UiKit.NewText(panel, "Subtitle", "Changes apply to everyone in the room.", 38f, Palette.Muted, UiKit.RegularFont, TextAnchor.MiddleCenter);
            subtitle.rectTransform.StretchTop(36f, 36f, 120f, 46f);

            int mafia = Mathf.Clamp(current.MafiaCount, 1, maxMafia);
            bool detective = current.IncludeDetective;
            bool doctor = current.IncludeDoctor;
            bool journalist = current.IncludeJournalist;
            bool lady = current.IncludeLady;
            bool reveal = current.RevealEliminatedRoles;

            // Row 0: Mafia count
            {
                RectTransform row = CreateRow(panel, "MafiaRow", rowsTop, rowW, rowH);
                AddRowLabels(row, "Mafia", "Number of killers in the game.", 280f);

                RectTransform ctrl = CreateControl(row, 280f, 84f, 30f);
                StepperControl stepper = AddStepper(ctrl,
                    () => mafia = Mathf.Max(1, mafia - 1),
                    () => mafia = Mathf.Min(maxMafia, mafia + 1));
                stepper.RefreshAction = () =>
                {
                    stepper.Value.text = mafia.ToString();
                    stepper.Minus.SetInteractable(mafia > 1);
                    stepper.Plus.SetInteractable(mafia < maxMafia);
                };
                stepper.Refresh();
            }

            // Row 1: Detective
            {
                RectTransform row = CreateRow(panel, "DetectiveRow", rowsTop + (rowH + rowGap), rowW, rowH);
                AddRowLabels(row, "Detective", "Can investigate one player each night.", 144f);

                RectTransform ctrl = CreateControl(row, 144f, 84f, 30f);
                ToggleControl toggle = AddToggle(ctrl, () => detective = !detective, () => detective);
                toggle.Refresh();
            }

            // Row 2: Doctor
            {
                RectTransform row = CreateRow(panel, "DoctorRow", rowsTop + 2f * (rowH + rowGap), rowW, rowH);
                AddRowLabels(row, "Doctor", "Protects one player from the night kill.", 144f);

                RectTransform ctrl = CreateControl(row, 144f, 84f, 30f);
                ToggleControl toggle = AddToggle(ctrl, () => doctor = !doctor, () => doctor);
                toggle.Refresh();
            }

            // Row 3: Journalist
            {
                RectTransform row = CreateRow(panel, "JournalistRow", rowsTop + 3f * (rowH + rowGap), rowW, rowH);
                AddRowLabels(row, "Journalist", "Checks whether two players share a team.", 144f);

                RectTransform ctrl = CreateControl(row, 144f, 84f, 30f);
                ToggleControl toggle = AddToggle(ctrl, () => journalist = !journalist, () => journalist);
                toggle.Refresh();
            }

            // Row 4: Lady
            {
                RectTransform row = CreateRow(panel, "LadyRow", rowsTop + 4f * (rowH + rowGap), rowW, rowH);
                AddRowLabels(row, "Lady", "Mafia side. Silences a player; takes over if Mafia dies.", 144f);

                RectTransform ctrl = CreateControl(row, 144f, 84f, 30f);
                ToggleControl toggle = AddToggle(ctrl, () => lady = !lady, () => lady);
                toggle.Refresh();
            }

            // Row 5: Reveal eliminated roles
            {
                RectTransform row = CreateRow(panel, "RevealRow", rowsTop + 5f * (rowH + rowGap), rowW, rowH);
                AddRowLabels(row, "Reveal roles on death", "Show a role when a player is eliminated.", 144f);

                RectTransform ctrl = CreateControl(row, 144f, 84f, 30f);
                ToggleControl toggle = AddToggle(ctrl, () => reveal = !reveal, () => reveal);
                toggle.Refresh();
            }

            // Footer buttons
            float inner = panelW - 64f;
            float cancelW = (inner - 16f) * 0.38f;
            UiButton cancel = UiKit.NewButton(panel, "CancelButton", "CANCEL", ButtonStyle.Secondary, Close, 44f);
            cancel.Rect.TopLeft(32f, footerTop, cancelW, footerH);

            UiButton save = UiKit.NewButton(panel, "SaveButton", "SAVE", ButtonStyle.Primary, () =>
            {
                var result = new GameSettings
                {
                    MafiaCount = mafia,
                    IncludeDetective = detective,
                    IncludeDoctor = doctor,
                    IncludeJournalist = journalist,
                    IncludeLady = lady,
                    RevealEliminatedRoles = reveal
                };
                Close();
                onSave?.Invoke(result);
            }, 44f);
            save.Rect.TopLeft(32f + cancelW + 16f, footerTop, inner - cancelW - 16f, footerH);
        }

        // ------------------------------------------------------------------
        // Building blocks
        // ------------------------------------------------------------------

        private sealed class StepperControl
        {
            public UiButton Minus;
            public UiButton Plus;
            public Text Value;
            public Action RefreshAction;

            public void Refresh()
            {
                RefreshAction?.Invoke();
            }
        }

        private sealed class ToggleControl
        {
            public UiButton Button;
            public Func<bool> Getter;
            public Action OnToggle;

            public void Refresh()
            {
                bool on = Getter();
                Button.SetLabel(on ? "ON" : "OFF");
                Button.SetColors(on ? Palette.Green : Palette.Panel3, on ? Palette.Text : Palette.Muted);
            }
        }

        private float PanelWidth()
        {
            float available = _root.rect.width > 1f ? _root.rect.width : 900f;
            return Mathf.Min(available - 56f, 940f);
        }

        private RectTransform CreateModal(string name, float panelWidth, float panelHeight)
        {
            Close();

            _current = UiKit.NewRect("ModalOverlay", _root).gameObject;
            var overlayRt = (RectTransform)_current.transform;
            overlayRt.Fill();
            var overlayImage = _current.AddComponent<Image>();
            overlayImage.color = Palette.Overlay;
            overlayImage.raycastTarget = true;

            Image panelImage = UiKit.NewRounded(_current.transform, name, Palette.Panel, true);
            _currentName = name;
            RectTransform panel = panelImage.rectTransform;
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = new Vector2(panelWidth, panelHeight);
            return panel;
        }

        private static RectTransform CreateRow(RectTransform panel, string name, float top, float width, float height)
        {
            RectTransform row = UiKit.NewRect(name, panel);
            row.TopLeft(32f, top, width, height);
            return row;
        }

        private static void AddRowLabels(RectTransform row, string label, string description, float controlWidth)
        {
            float right = controlWidth + 28f;
            Text labelText = UiKit.NewText(row, "Label", label, 44f, Palette.Text, UiKit.BoldFont, TextAnchor.MiddleLeft);
            labelText.rectTransform.StretchTop(24f, right, 4f, 52f);
            labelText.horizontalOverflow = HorizontalWrapMode.Wrap;
            labelText.verticalOverflow = VerticalWrapMode.Truncate;

            Text desc = UiKit.NewText(row, "Description", description, 34f, Palette.Muted, UiKit.RegularFont, TextAnchor.UpperLeft, true);
            desc.rectTransform.StretchTop(24f, right, 56f, 76f);
            desc.lineSpacing = 1.02f;
        }

        private static RectTransform CreateControl(RectTransform row, float width, float height, float top)
        {
            RectTransform ctrl = UiKit.NewRect("Control", row);
            ctrl.TopRight(24f, top, width, height);
            return ctrl;
        }

        private static StepperControl AddStepper(RectTransform ctrl, Action onMinus, Action onPlus)
        {
            var stepper = new StepperControl();

            stepper.Minus = UiKit.NewButton(ctrl, "Minus", "-", ButtonStyle.Secondary, () =>
            {
                onMinus();
                stepper.Refresh();
            }, 48f, null, TextAnchor.MiddleCenter, 0f);
            stepper.Minus.Rect.TopLeft(0f, 0f, 84f, 84f);

            stepper.Plus = UiKit.NewButton(ctrl, "Plus", "+", ButtonStyle.Secondary, () =>
            {
                onPlus();
                stepper.Refresh();
            }, 48f, null, TextAnchor.MiddleCenter, 0f);
            stepper.Plus.Rect.TopLeft(196f, 0f, 84f, 84f);

            stepper.Value = UiKit.NewText(ctrl, "Value", string.Empty, 48f, Palette.Text, UiKit.BoldFont, TextAnchor.MiddleCenter);
            stepper.Value.rectTransform.TopLeft(84f, 0f, 112f, 84f);

            return stepper;
        }

        private static ToggleControl AddToggle(RectTransform ctrl, Action onToggle, Func<bool> getter)
        {
            var toggle = new ToggleControl { Getter = getter };
            toggle.Button = UiKit.NewButton(ctrl, "Toggle", "OFF", ButtonStyle.Secondary, () =>
            {
                toggle.OnToggle?.Invoke();
                toggle.Refresh();
            }, 40f);
            toggle.Button.Rect.TopLeft(0f, 0f, 144f, 84f);
            toggle.OnToggle = onToggle;
            return toggle;
        }
    }
}
