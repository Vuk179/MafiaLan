using System;
using System.Collections.Generic;
using System.Linq;

namespace Mafia.Core
{
    /// <summary>
    /// Host-authoritative Mafia rules engine. Pure C# with no Unity dependencies,
    /// so every rule can be unit tested and reused by the host session.
    ///
    /// Flow (same starting point as the original Android project):
    ///   Day 1 (discuss + vote) -> Night 1 (roles act) -> Day 2 -> ... -> GameOver
    /// A day ends when every living, connected player has voted, or the host ends it.
    /// A night ends when every living, connected night role has acted; there are no timers.
    /// </summary>
    public sealed class MafiaGame
    {
        private const int MaxFeedEntries = 120;

        private readonly Dictionary<NightActionKind, NightActionHandler> _handlers = new Dictionary<NightActionKind, NightActionHandler>();
        private readonly List<PlayerState> _players = new List<PlayerState>();
        private readonly List<FeedEntry> _feed = new List<FeedEntry>();
        private readonly Dictionary<string, List<string>> _nightActions = new Dictionary<string, List<string>>();
        private readonly Dictionary<string, List<string>> _nightDrafts = new Dictionary<string, List<string>>();
        private readonly HashSet<string> _protectedThisNight = new HashSet<string>();
        private readonly Dictionary<string, string> _lastProtectedTargets = new Dictionary<string, string>();
        private readonly Dictionary<NightActionKind, int> _actionOrder = new Dictionary<NightActionKind, int>();

        private int _feedSeq;

        public GamePhase Phase { get; private set; } = GamePhase.Lobby;
        public int DayNumber { get; private set; }
        public GameSettings Settings { get; private set; }
        public string WinnerTeam { get; private set; }

        public IReadOnlyList<PlayerState> Players => _players;
        public IReadOnlyList<FeedEntry> Feed => _feed;

        public MafiaGame(IEnumerable<NightActionHandler> handlers = null)
        {
            if (handlers == null) handlers = NightActionRegistry.CreateDefaultHandlers();
            foreach (var handler in handlers)
            {
                if (handler == null) continue;
                _handlers[handler.Kind] = handler;
            }
        }

        // ------------------------------------------------------------------
        // Lifecycle
        // ------------------------------------------------------------------

        /// <summary>
        /// Starts a fresh match. <paramref name="extraRoles"/> lets callers (and future
        /// role packs) inject additional roles into the deck before Citizens fill the
        /// remaining seats — see docs/ADDING_ROLES.md.
        /// </summary>
        public void StartGame(GameSettings settings, IEnumerable<PlayerState> players, int? seed = null, IEnumerable<RoleDefinition> extraRoles = null)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (players == null) throw new ArgumentNullException(nameof(players));

            var source = players.ToList();
            var settingsCopy = settings.Clone();
            settingsCopy.Clamp();

            string invalid = settingsCopy.ValidateFor(source.Count);
            if (invalid != null) throw new InvalidOperationException(invalid);

            var ids = new HashSet<string>();
            foreach (var p in source)
            {
                if (p == null) throw new ArgumentException("Player list contains null.");
                if (string.IsNullOrEmpty(p.Id)) throw new ArgumentException("Every player needs an id.");
                if (!ids.Add(p.Id)) throw new ArgumentException("Duplicate player id: " + p.Id);
            }

            _players.Clear();
            _feed.Clear();
            _nightActions.Clear();
            _nightDrafts.Clear();
            _protectedThisNight.Clear();
            _lastProtectedTargets.Clear();
            _actionOrder.Clear();
            _feedSeq = 0;
            WinnerTeam = null;
            Settings = settingsCopy;

            foreach (var p in source)
            {
                _players.Add(new PlayerState
                {
                    Id = p.Id,
                    Name = p.Name,
                    IsHost = p.IsHost,
                    IsAlive = true,
                    IsConnected = p.IsConnected,
                    IsSilenced = false,
                    NightTrustId = null,
                    NightDistrustId = null
                });
            }

            // Build the role deck: special roles first, then Citizens fill the rest.
            var deck = new List<RoleDefinition>();
            for (int i = 0; i < settingsCopy.MafiaCount; i++) deck.Add(RoleCatalog.Mafia);
            if (settingsCopy.IncludeDetective && deck.Count < _players.Count) deck.Add(RoleCatalog.Detective);
            if (settingsCopy.IncludeDoctor && deck.Count < _players.Count) deck.Add(RoleCatalog.Doctor);
            if (settingsCopy.IncludeJournalist && deck.Count < _players.Count) deck.Add(RoleCatalog.Journalist);
            if (settingsCopy.IncludeLady && deck.Count < _players.Count) deck.Add(RoleCatalog.Lady);
            if (extraRoles != null)
            {
                foreach (RoleDefinition extra in extraRoles)
                {
                    if (extra == null) continue;
                    if (deck.Count >= _players.Count) break;
                    deck.Add(extra);
                }
            }
            while (deck.Count < _players.Count) deck.Add(RoleCatalog.Citizen);

            // Night resolution order comes from the roles actually in play, so custom
            // roles work even if they were never added to the global catalog.
            foreach (RoleDefinition role in deck)
            {
                if (role.NightAction == null) continue;
                NightActionKind kind = role.NightAction.Kind;
                if (!_actionOrder.TryGetValue(kind, out int existing) || role.NightAction.Order < existing)
                {
                    _actionOrder[kind] = role.NightAction.Order;
                }
            }

            var rng = seed.HasValue ? new Random(seed.Value) : new Random();
            for (int i = deck.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                RoleDefinition tmp = deck[i];
                deck[i] = deck[j];
                deck[j] = tmp;
            }

            for (int i = 0; i < _players.Count; i++)
            {
                _players[i].RoleId = deck[i].Id;
                _players[i].VoteChoice = null;
                _players[i].HasActedThisNight = false;
                _players[i].NightTargetId = null;
            }

            Phase = GamePhase.Day;
            DayNumber = 1;
            AddFeed("Day 1 begins. Discuss, then vote — or skip to move on.", "day");
        }

        /// <summary>Returns the game to a clean lobby state after a match.</summary>
        public void ResetToLobby()
        {
            Phase = GamePhase.Lobby;
            DayNumber = 0;
            Settings = null;
            WinnerTeam = null;
            _players.Clear();
            _feed.Clear();
            _nightActions.Clear();
            _nightDrafts.Clear();
            _protectedThisNight.Clear();
            _lastProtectedTargets.Clear();
            _actionOrder.Clear();
            _feedSeq = 0;
        }

        // ------------------------------------------------------------------
        // Day phase
        // ------------------------------------------------------------------

        /// <summary>choice is "skip" or the id of another living player. Votes may be changed until day ends.</summary>
        public bool SubmitVote(string playerId, string choice, out string error)
        {
            error = null;
            if (Phase != GamePhase.Day)
            {
                error = "Voting is only possible during the day.";
                return false;
            }

            PlayerState voter = GetPlayer(playerId);
            if (voter == null)
            {
                error = "You are not part of this game.";
                return false;
            }
            if (!voter.IsAlive)
            {
                error = "You are dead and cannot vote.";
                return false;
            }
            if (!voter.IsConnected)
            {
                error = "You are disconnected.";
                return false;
            }
            if (string.IsNullOrEmpty(choice))
            {
                error = "Choose a player or skip.";
                return false;
            }

            if (string.Equals(choice, GameConstants.SkipVote, StringComparison.OrdinalIgnoreCase))
            {
                voter.VoteChoice = GameConstants.SkipVote;
            }
            else
            {
                PlayerState target = GetPlayer(choice);
                if (target == null) { error = "That player does not exist."; return false; }
                if (!target.IsAlive) { error = "That player is already out of the game."; return false; }
                if (target.Id == voter.Id) { error = "You cannot vote for yourself."; return false; }
                voter.VoteChoice = target.Id;
            }

            if (AllDayVotesIn()) ResolveDay();
            return true;
        }

        /// <summary>Host override to finish the day without waiting for all votes.</summary>
        public bool HostEndDay(out string error)
        {
            error = null;
            if (Phase != GamePhase.Day)
            {
                error = "The day is not running.";
                return false;
            }
            ResolveDay();
            return true;
        }

        private bool AllDayVotesIn()
        {
            bool any = false;
            foreach (var p in _players)
            {
                if (!p.IsAlive || !p.IsConnected) continue;
                any = true;
                if (p.VoteChoice == null) return false;
            }
            return any;
        }

        private void ResolveDay()
        {
            var counts = new Dictionary<string, int>();
            int skipCount = 0;

            foreach (var p in _players)
            {
                if (!p.IsAlive || !p.IsConnected || p.VoteChoice == null) continue;
                if (p.VoteChoice == GameConstants.SkipVote)
                {
                    skipCount++;
                }
                else
                {
                    counts.TryGetValue(p.VoteChoice, out int c);
                    counts[p.VoteChoice] = c + 1;
                }
            }

            string eliminated = null;
            int best = 0;
            bool tied = false;
            foreach (var kv in counts)
            {
                if (kv.Value > best)
                {
                    best = kv.Value;
                    eliminated = kv.Key;
                    tied = false;
                }
                else if (kv.Value == best && best > 0)
                {
                    tied = true;
                }
            }

            // A strict plurality is required. Ties or a skip tally that matches the
            // top player mean nobody is removed today.
            if (eliminated != null && !tied && best > skipCount && IsAlive(eliminated))
            {
                ClearVotes();
                Eliminate(eliminated, DeathCause.Vote);
            }
            else
            {
                ClearVotes();
                AddFeed("No one was eliminated. The town goes to sleep.", "vote");
            }

            string winner = CheckWinner();
            if (winner != null)
            {
                EndGame(winner);
                return;
            }
            BeginNight();
        }

        private void ClearVotes()
        {
            foreach (var p in _players) p.VoteChoice = null;
        }

        // ------------------------------------------------------------------
        // Night phase
        // ------------------------------------------------------------------

        /// <summary>Submits (or locks in) a night action. Each actor may act once per night.</summary>
        public bool SubmitNightAction(string playerId, IReadOnlyList<string> targets, out string error)
        {
            error = null;
            if (Phase != GamePhase.Night)
            {
                error = "Night actions are only possible during the night.";
                return false;
            }

            PlayerState actor = GetPlayer(playerId);
            if (actor == null) { error = "You are not part of this game."; return false; }
            if (!actor.IsAlive) { error = "You are dead and cannot act."; return false; }
            if (!actor.IsConnected) { error = "You are disconnected."; return false; }

            RoleDefinition role = actor.Role;
            NightActionSpec spec = role.NightAction;
            if (spec == null) { error = "Your role has no night action."; return false; }

            if (!_handlers.TryGetValue(spec.Kind, out NightActionHandler handler))
            {
                error = "This role's mechanic is not available.";
                return false;
            }
            if (_nightActions.ContainsKey(actor.Id))
            {
                error = "You have already acted tonight.";
                return false;
            }

            var cleaned = new List<string>();
            if (targets != null)
            {
                foreach (string t in targets)
                {
                    if (string.IsNullOrEmpty(t)) { error = "Invalid target."; return false; }
                    if (cleaned.Contains(t)) { error = "Targets must be different players."; return false; }
                    cleaned.Add(t);
                }
            }

            string targetError = ValidateNightTargets(actor, role, spec, handler, cleaned);
            if (targetError != null) { error = targetError; return false; }

            _nightActions[actor.Id] = cleaned;
            _nightDrafts.Remove(actor.Id);
            actor.HasActedThisNight = true;
            actor.NightTargetId = cleaned.Count > 0 ? string.Join(",", cleaned) : string.Empty;

            if (AllNightActorsDone()) ResolveNight();
            return true;
        }

        /// <summary>
        /// Shares a tentative night pick with the rest of the bad team (the live team board).
        /// Drafts never count as an action and never resolve the night. An empty list clears it.
        /// </summary>
        public bool SubmitNightDraft(string playerId, IReadOnlyList<string> targets, out string error)
        {
            error = null;
            if (Phase != GamePhase.Night)
            {
                error = "Picks can only be shared during the night.";
                return false;
            }

            PlayerState actor = GetPlayer(playerId);
            if (actor == null) { error = "You are not part of this game."; return false; }
            if (!actor.IsAlive) { error = "You are dead and cannot act."; return false; }
            if (!actor.IsConnected) { error = "You are disconnected."; return false; }

            RoleDefinition role = actor.Role;
            if (role.Team != Team.Mafia)
            {
                error = "Only the Mafia team shares picks.";
                return false;
            }
            if (_nightActions.ContainsKey(actor.Id))
            {
                error = "You have already locked in your pick.";
                return false;
            }
            if (targets == null || targets.Count == 0)
            {
                _nightDrafts.Remove(actor.Id);
                return true;
            }

            NightActionSpec spec = role.NightAction;
            if (spec == null) { error = "Your role has no night action."; return false; }
            if (!_handlers.TryGetValue(spec.Kind, out NightActionHandler handler))
            {
                error = "This role's mechanic is not available.";
                return false;
            }

            var cleaned = new List<string>();
            foreach (string t in targets)
            {
                if (string.IsNullOrEmpty(t)) { error = "Invalid target."; return false; }
                if (cleaned.Contains(t)) { error = "Targets must be different players."; return false; }
                cleaned.Add(t);
            }

            string targetError = ValidateNightTargets(actor, role, spec, handler, cleaned);
            if (targetError != null) { error = targetError; return false; }

            _nightDrafts[actor.Id] = cleaned;
            return true;
        }

        /// <summary>
        /// Saves a Citizen's optional night check-in: who they trust and who they do not
        /// trust. Both answers are optional (null/empty leaves them unset) and must name
        /// different living players other than the writer. Answers never affect the night
        /// resolution; they become private notebook notes at dawn.
        /// </summary>
        public bool SubmitNightNote(string playerId, string trustId, string distrustId, out string error)
        {
            error = null;
            if (Phase != GamePhase.Night)
            {
                error = "Night notes can only be written during the night.";
                return false;
            }

            PlayerState actor = GetPlayer(playerId);
            if (actor == null) { error = "You are not part of this game."; return false; }
            if (!actor.IsAlive) { error = "You are dead and cannot write notes."; return false; }
            if (!actor.IsConnected) { error = "You are disconnected."; return false; }
            if (!IsCitizenRole(actor.Role))
            {
                error = "Only Citizens answer the night question.";
                return false;
            }

            string trust = NormalizeNoteTarget(actor, trustId, out error);
            if (error != null) return false;
            string distrust = NormalizeNoteTarget(actor, distrustId, out error);
            if (error != null) return false;
            if (trust != null && distrust != null && trust == distrust)
            {
                error = "Choose different players to trust and not trust.";
                return false;
            }

            actor.NightTrustId = trust;
            actor.NightDistrustId = distrust;
            return true;
        }

        private string NormalizeNoteTarget(PlayerState actor, string targetId, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(targetId)) return null;

            PlayerState target = GetPlayer(targetId);
            if (target == null) { error = "That player does not exist."; return null; }
            if (!target.IsAlive) { error = "That player is already out of the game."; return null; }
            if (target.Id == actor.Id) { error = "You cannot choose yourself."; return null; }
            return target.Id;
        }

        /// <summary>
        /// Adds a private trust/distrust note to the writer's notebook right away. Any
        /// living, connected player may write notes at any time during the day or the
        /// night, about any other living player. Notes never affect the game state.
        /// </summary>
        public bool AddNotebookNote(string playerId, bool trust, string targetId, out string error)
        {
            error = null;
            if (Phase != GamePhase.Day && Phase != GamePhase.Night)
            {
                error = "Notes can only be written during a game.";
                return false;
            }

            PlayerState actor = GetPlayer(playerId);
            if (actor == null) { error = "You are not part of this game."; return false; }
            if (!actor.IsAlive) { error = "You are dead and cannot write notes."; return false; }
            if (!actor.IsConnected) { error = "You are disconnected."; return false; }

            PlayerState target = GetPlayer(targetId);
            if (target == null) { error = "That player does not exist."; return false; }
            if (!target.IsAlive) { error = "That player is already out of the game."; return false; }
            if (target.Id == actor.Id) { error = "You cannot choose yourself."; return false; }

            string when = Phase == GamePhase.Day ? "Day " : "Night ";
            string verb = trust ? ": You trusted " : ": You did not trust ";
            AddPrivateNote(actor.Id, when + DayNumber + verb + target.Name + ".");
            return true;
        }

        /// <summary>True for the plain town role with no night action.</summary>
        public static bool IsCitizenRole(RoleDefinition role)
        {
            return role != null && role.Id == RoleCatalog.Citizen.Id;
        }

        private string ValidateNightTargets(PlayerState actor, RoleDefinition role, NightActionSpec spec, NightActionHandler handler, List<string> targets)
        {
            if (targets.Count < spec.MinTargets || targets.Count > spec.MaxTargets)
            {
                return spec.MinTargets == spec.MaxTargets
                    ? "Choose exactly " + spec.MinTargets + " target" + (spec.MinTargets == 1 ? "." : "s.")
                    : "Choose between " + spec.MinTargets + " and " + spec.MaxTargets + " targets.";
            }

            foreach (string targetId in targets)
            {
                PlayerState target = GetPlayer(targetId);
                if (target == null) return "That player does not exist.";
                if (!target.IsAlive && !spec.CanTargetDead) return "That player is already out of the game.";
                if (target.Id == actor.Id && !spec.CanTargetSelf) return "You cannot target yourself.";
                if (target.Role.Team == role.Team && !spec.CanTargetSameTeam)
                {
                    return "You cannot target a member of your own team.";
                }
            }

            return handler.Validate(this, actor, targets);
        }

        private bool AllNightActorsDone()
        {
            bool any = false;
            foreach (var p in _players)
            {
                if (!p.IsAlive || !p.IsConnected) continue;
                RoleDefinition role = p.Role;
                if (role.NightAction == null || !_handlers.ContainsKey(role.NightAction.Kind)) continue;
                any = true;
                if (!_nightActions.ContainsKey(p.Id)) return false;
            }
            return any;
        }

        private void BeginNight()
        {
            Phase = GamePhase.Night;
            _nightActions.Clear();
            _nightDrafts.Clear();
            _protectedThisNight.Clear();

            foreach (var p in _players)
            {
                p.VoteChoice = null;
                p.HasActedThisNight = false;
                p.NightTargetId = null;
                p.NightTrustId = null;
                p.NightDistrustId = null;
                p.IsSilenced = false; // the Lady's silence only covers the day that just ended
            }

            AddFeed("Night " + DayNumber + " falls. Special roles, check your phones.", "night");
        }

        private void ResolveNight()
        {
            int aliveBefore = _players.Count(p => p.IsAlive);

            var orderedHandlers = _handlers.Values
                .Select(h => new { Handler = h, Order = ActionOrderFor(h.Kind) })
                .OrderBy(x => x.Order)
                .ThenBy(x => (int)x.Handler.Kind)
                .ToList();

            foreach (var entry in orderedHandlers)
            {
                var actions = new List<NightAction>();
                foreach (var kv in _nightActions)
                {
                    PlayerState actor = GetPlayer(kv.Key);
                    if (actor == null) continue;
                    NightActionSpec spec = actor.Role.NightAction;
                    if (spec == null || spec.Kind != entry.Handler.Kind) continue;
                    actions.Add(new NightAction { ActorId = kv.Key, Targets = new List<string>(kv.Value) });
                }
                if (actions.Count > 0) entry.Handler.Resolve(this, actions);
            }

            // A Doctor who did not act tonight did not protect anyone, so last night's
            // target no longer blocks them from protecting themselves tomorrow.
            foreach (var p in _players)
            {
                RoleDefinition role = p.Role;
                if (role != null && role.NightAction != null &&
                    role.NightAction.Kind == NightActionKind.Protect &&
                    !_nightActions.ContainsKey(p.Id))
                {
                    _lastProtectedTargets.Remove(p.Id);
                }
            }

            _nightActions.Clear();
            _nightDrafts.Clear();
            _protectedThisNight.Clear();

            // Citizens' optional night check-ins become private notebook notes at dawn.
            foreach (var p in _players)
            {
                if (!string.IsNullOrEmpty(p.NightTrustId))
                {
                    PlayerState trusted = GetPlayer(p.NightTrustId);
                    if (trusted != null)
                    {
                        AddPrivateNote(p.Id, "Night " + DayNumber + ": You trusted " + trusted.Name + ".");
                    }
                }
                if (!string.IsNullOrEmpty(p.NightDistrustId))
                {
                    PlayerState distrusted = GetPlayer(p.NightDistrustId);
                    if (distrusted != null)
                    {
                        AddPrivateNote(p.Id, "Night " + DayNumber + ": You did not trust " + distrusted.Name + ".");
                    }
                }
                p.NightTrustId = null;
                p.NightDistrustId = null;
            }

            int aliveAfter = _players.Count(p => p.IsAlive);
            if (aliveAfter == aliveBefore)
            {
                AddFeed("Morning comes, and nobody was found dead.", "day");
            }

            string winner = CheckWinner();
            if (winner != null)
            {
                EndGame(winner);
                return;
            }

            DayNumber++;
            Phase = GamePhase.Day;
            ClearVotes();
            foreach (var p in _players)
            {
                p.HasActedThisNight = false;
                p.NightTargetId = null;
            }
            AddFeed("Day " + DayNumber + " begins. Discuss, then vote — or skip to move on.", "day");
        }

        private int ActionOrderFor(NightActionKind kind)
        {
            return _actionOrder.TryGetValue(kind, out int order) ? order : 100;
        }

        // ------------------------------------------------------------------
        // Connections, elimination and win conditions
        // ------------------------------------------------------------------

        /// <summary>Updates a player's connection state. Disconnected players abstain and stop blocking night.</summary>
        public void SetConnected(string playerId, bool connected)
        {
            PlayerState player = GetPlayer(playerId);
            if (player == null || player.IsConnected == connected) return;

            player.IsConnected = connected;
            if (connected)
            {
                AddFeed(player.Name + " reconnected.", "system");
            }
            else
            {
                if (player.VoteChoice != null) player.VoteChoice = null;
                _nightDrafts.Remove(playerId);
                AddFeed(player.Name + " disconnected.", "system");
            }

            if (Phase == GamePhase.Day)
            {
                if (AllDayVotesIn()) ResolveDay();
            }
            else if (Phase == GamePhase.Night)
            {
                if (AllNightActorsDone()) ResolveNight();
            }
        }

        public bool Eliminate(string playerId, DeathCause cause)
        {
            PlayerState player = GetPlayer(playerId);
            if (player == null || !player.IsAlive) return false;

            player.IsAlive = false;
            player.VoteChoice = null;
            player.HasActedThisNight = false;
            player.NightTargetId = null;
            player.IsSilenced = false;
            _nightDrafts.Remove(playerId);

            string how = cause == DeathCause.Vote
                ? " was eliminated by the town vote."
                : " was found dead at dawn.";
            string roleText = Settings != null && Settings.RevealEliminatedRoles
                ? " Their role was " + player.Role.DisplayName + "."
                : " Their role was not revealed.";
            AddFeed(player.Name + how + roleText, "death");

            // With the last Mafia gone, a living Lady takes over the family and becomes Mafia.
            PromoteLadiesIfMafiaGone();
            return true;
        }

        /// <summary>
        /// Lady succession: if no living killer remains and a Lady is still alive, she
        /// becomes Mafia (gets the night kill, counts as a killer for parity, wins as Mafia).
        /// </summary>
        private void PromoteLadiesIfMafiaGone()
        {
            bool killerAlive = false;
            var ladies = new List<PlayerState>();
            foreach (var p in _players)
            {
                if (!p.IsAlive) continue;
                if (IsKiller(p.Role)) killerAlive = true;
                else if (p.Role.Id == RoleCatalog.Lady.Id) ladies.Add(p);
            }
            if (killerAlive || ladies.Count == 0) return;

            foreach (var lady in ladies)
            {
                lady.RoleId = RoleCatalog.Mafia.Id;
                lady.HasActedThisNight = false;
                lady.NightTargetId = null;
                _nightActions.Remove(lady.Id);
                _nightDrafts.Remove(lady.Id);
            }

            AddFeed("The Mafia is gone — the Lady takes over the family and becomes Mafia.", "night");
        }

        private string CheckWinner()
        {
            int mafia = 0;
            int others = 0;
            foreach (var p in _players)
            {
                if (!p.IsAlive) continue;
                if (IsKiller(p.Role)) mafia++;
                else others++;
            }
            if (mafia == 0) return "town";
            if (mafia >= others) return "mafia";
            return null;
        }

        /// <summary>
        /// Only killers (roles with a Kill night action) drive the win condition.
        /// The Lady belongs to the bad team for information (Journalist, Detective,
        /// teammates), but while a Mafia lives her seat counts as an "other" for
        /// parity. Once the last Mafia is eliminated she is promoted to Mafia and
        /// becomes a killer herself (see <see cref="PromoteLadiesIfMafiaGone"/>).
        /// &lt;/summary&gt;
        private static bool IsKiller(RoleDefinition role)
        {
            return role != null && role.NightAction != null && role.NightAction.Kind == NightActionKind.Kill;
        }

        private void EndGame(string winner)
        {
            WinnerTeam = winner;
            Phase = GamePhase.GameOver;
            _nightActions.Clear();
            _nightDrafts.Clear();
            _protectedThisNight.Clear();
            ClearVotes();

            AddFeed(
                winner == "mafia"
                    ? "GAME OVER — The Mafia has taken over the town."
                    : "GAME OVER — The town has rooted out the Mafia.",
                "win");
        }

        // ------------------------------------------------------------------
        // Helpers used by handlers
        // ------------------------------------------------------------------

        public PlayerState GetPlayer(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < _players.Count; i++)
            {
                if (_players[i].Id == id) return _players[i];
            }
            return null;
        }

        public bool IsAlive(string id)
        {
            PlayerState p = GetPlayer(id);
            return p != null && p.IsAlive;
        }

        public bool IsProtected(string id)
        {
            return _protectedThisNight.Contains(id);
        }

        /// <summary>Marks a player as protected from the night kill (used by the Doctor).</summary>
        public void ProtectForNight(string id)
        {
            if (!string.IsNullOrEmpty(id)) _protectedThisNight.Add(id);
        }

        /// <summary>The player the Doctor protected on the previous night, or null.</summary>
        public string GetLastProtectedTarget(string doctorId)
        {
            if (string.IsNullOrEmpty(doctorId)) return null;
            return _lastProtectedTargets.TryGetValue(doctorId, out string target) ? target : null;
        }

        /// <summary>Remembers tonight's Doctor target so it cannot be repeated the next night.</summary>
        public void RememberLastProtectedTarget(string doctorId, string targetId)
        {
            if (string.IsNullOrEmpty(doctorId) || string.IsNullOrEmpty(targetId)) return;
            _lastProtectedTargets[doctorId] = targetId;
        }

        /// <summary>Marks a player as silenced for the current day (cannot talk, can still vote).</summary>
        public void SilenceForDay(string id)
        {
            PlayerState player = GetPlayer(id);
            if (player != null && player.IsAlive) player.IsSilenced = true;
        }

        public void AddSystemFeed(string text, string tone)
        {
            AddFeed(text, tone);
        }

        public void AddPrivateNote(string playerId, string text)
        {
            PlayerState player = GetPlayer(playerId);
            if (player != null && !string.IsNullOrEmpty(text)) player.PrivateNotes.Add(text);
        }

        private void AddFeed(string text, string tone)
        {
            _feed.Add(new FeedEntry { Id = ++_feedSeq, Text = text, Tone = tone });
            if (_feed.Count > MaxFeedEntries) _feed.RemoveAt(0);
        }

        // ------------------------------------------------------------------
        // Snapshots
        // ------------------------------------------------------------------

        /// <summary>Builds the personalized state sent to one viewer. Private data never leaves the host.</summary>
        public GameSnapshot BuildSnapshot(string viewerId)
        {
            PlayerState viewer = GetPlayer(viewerId);
            RoleDefinition viewerRole = viewer?.Role;

            var snapshot = new GameSnapshot
            {
                phase = Phase == GamePhase.Day ? "day" : Phase == GamePhase.Night ? "night" : Phase == GamePhase.GameOver ? "gameover" : "lobby",
                dayNumber = DayNumber,
                youId = viewerId ?? string.Empty,
                youRoleId = viewerRole?.Id ?? string.Empty,
                youRoleName = viewerRole?.DisplayName ?? string.Empty,
                youRoleDescription = viewerRole?.Description ?? string.Empty,
                youRoleColorHex = viewerRole?.ColorHex ?? "#FFFFFF",
                youTeam = viewerRole != null ? RoleCatalog.TeamDisplayName(viewerRole.Team) : string.Empty,
                youAlive = viewer != null && viewer.IsAlive,
                youSilenced = Phase == GamePhase.Day && viewer != null && viewer.IsAlive && viewer.IsSilenced,
                youVoteChoice = viewer?.VoteChoice,
                youTrustId = Phase == GamePhase.Night && viewer != null && viewer.IsAlive && viewer.IsConnected ? viewer.NightTrustId : null,
                youDistrustId = Phase == GamePhase.Night && viewer != null && viewer.IsAlive && viewer.IsConnected ? viewer.NightDistrustId : null,
                revealRoles = Settings != null && Settings.RevealEliminatedRoles,
                canEndDay = viewer != null && viewer.IsHost && Phase == GamePhase.Day,
                aliveCount = _players.Count(p => p.IsAlive),
                connectedCount = _players.Count(p => p.IsConnected)
            };

            var teammates = new List<string>();
            if (viewer != null && viewerRole.Team == Team.Mafia)
            {
                foreach (var p in _players)
                {
                    if (p.Id != viewer.Id && p.Role.Team == Team.Mafia) teammates.Add(p.Id);
                }
            }
            snapshot.teammateIds = teammates.ToArray();
            snapshot.notes = viewer != null ? viewer.PrivateNotes.ToArray() : new string[0];
            snapshot.teamBoard = BuildTeamBoard(viewer, viewerRole);

            var playerViews = new List<GamePlayerView>();
            foreach (var p in _players)
            {
                bool teammate = viewer != null && viewerRole.Team == Team.Mafia && p.Id != viewer.Id && p.Role.Team == Team.Mafia;
                var pv = new GamePlayerView
                {
                    id = p.Id,
                    name = p.Name,
                    isHost = p.IsHost,
                    alive = p.IsAlive,
                    connected = p.IsConnected,
                    isYou = viewer != null && p.Id == viewer.Id,
                    isMafiaTeammate = teammate,
                    voteChoice = p.VoteChoice,
                    silenced = Phase == GamePhase.Day && p.IsAlive && p.IsSilenced,
                    hasActed = p.HasActedThisNight
                };

                if (Phase == GamePhase.Day)
                {
                    int count = 0;
                    foreach (var voter in _players)
                    {
                        if (voter.IsAlive && voter.IsConnected && voter.VoteChoice == p.Id) count++;
                    }
                    pv.votesReceived = count;
                }

                // Bad-team members know each other's real role (Mafia or Lady); everyone
                // learns the full roster at game over.
                if (Phase == GamePhase.GameOver || teammate)
                {
                    pv.roleId = p.Role.Id;
                    pv.roleName = p.Role.DisplayName;
                    pv.roleColorHex = p.Role.ColorHex;
                    pv.isMafia = p.Role.Team == Team.Mafia;
                }
                playerViews.Add(pv);
            }
            snapshot.players = playerViews.ToArray();

            // Night prompt + valid targets (computed so the UI cannot offer illegal choices).
            if (Phase == GamePhase.Night && viewer != null && viewer.IsAlive && viewer.IsConnected)
            {
                NightActionSpec spec = viewerRole.NightAction;
                if (spec != null && _handlers.TryGetValue(spec.Kind, out NightActionHandler handler))
                {
                    var prompt = new NightPromptView
                    {
                        kind = spec.KindId,
                        title = spec.PromptTitle,
                        confirmLabel = spec.ConfirmLabel,
                        minTargets = spec.MinTargets,
                        maxTargets = spec.MaxTargets
                    };
                    var validTargets = new List<string>();
                    foreach (var p in _players)
                    {
                        if (IsValidTarget(viewer, viewerRole, spec, handler, p)) validTargets.Add(p.Id);
                    }
                    prompt.targetIds = validTargets.ToArray();

                    if (_nightActions.TryGetValue(viewer.Id, out List<string> submitted))
                    {
                        prompt.alreadyActed = true;
                        prompt.submittedTargetIds = submitted.ToArray();
                    }
                    snapshot.prompt = prompt;
                }
            }

            snapshot.feed = _feed.Select(f => new GameFeedView { id = f.Id, text = f.Text, tone = f.Tone }).ToArray();

            if (Phase == GamePhase.GameOver)
            {
                bool mafiaWon = WinnerTeam == "mafia";
                snapshot.gameOver = new GameOverView
                {
                    winner = WinnerTeam ?? "town",
                    title = mafiaWon ? "MAFIA WINS" : "TOWN WINS",
                    subtitle = mafiaWon
                        ? "The Mafia has taken over the town."
                        : "The town has rooted out every last gangster.",
                    reveals = _players.Select(p => new GameRevealView
                    {
                        name = p.Name,
                        roleName = p.Role.DisplayName,
                        roleColorHex = p.Role.ColorHex,
                        team = RoleCatalog.TeamDisplayName(p.Role.Team),
                        alive = p.IsAlive,
                        isYou = viewer != null && p.Id == viewer.Id
                    }).ToArray()
                };
            }

            return snapshot;
        }

        /// <summary>
        /// Live pick board for the bad team. Built only into snapshots of living, connected
        /// Mafia-side viewers, and only when at least two bad-team members are active.
        /// </summary>
        private TeamBoardView BuildTeamBoard(PlayerState viewer, RoleDefinition viewerRole)
        {
            if (Phase != GamePhase.Night) return null;
            if (viewer == null || !viewer.IsAlive || !viewer.IsConnected) return null;
            if (viewerRole == null || viewerRole.Team != Team.Mafia) return null;

            var members = new List<PlayerState>();
            foreach (var p in _players)
            {
                if (p.IsAlive && p.IsConnected && p.Role.Team == Team.Mafia) members.Add(p);
            }
            if (members.Count < 2) return null;

            var rows = new List<TeamBoardRowView>();
            foreach (var member in members)
            {
                NightActionSpec spec = member.Role.NightAction;
                bool lockedIn = _nightActions.ContainsKey(member.Id);
                List<string> targets = null;
                if (lockedIn)
                {
                    _nightActions.TryGetValue(member.Id, out targets);
                }
                else
                {
                    _nightDrafts.TryGetValue(member.Id, out targets);
                }

                rows.Add(new TeamBoardRowView
                {
                    playerId = member.Id,
                    name = member.Name,
                    roleName = member.Role.DisplayName,
                    roleColorHex = member.Role.ColorHex,
                    actionKind = spec != null ? spec.KindId : string.Empty,
                    targetIds = targets != null ? targets.ToArray() : new string[0],
                    lockedIn = lockedIn
                });
            }

            return new TeamBoardView { rows = rows.ToArray() };
        }

        private bool IsValidTarget(PlayerState actor, RoleDefinition role, NightActionSpec spec, NightActionHandler handler, PlayerState target)
        {
            if (!target.IsAlive && !spec.CanTargetDead) return false;
            if (target.Id == actor.Id && !spec.CanTargetSelf) return false;
            if (target.Role.Team == role.Team && !spec.CanTargetSameTeam) return false;

            if (handler == null) return true;

            // Single-target actions (Doctor, Lady, Detective...): the handler's custom
            // rules decide per candidate, so impossible choices never reach the UI
            // (for example the Doctor cannot protect themselves two nights in a row).
            if (spec.MaxTargets <= 1)
            {
                return handler.Validate(this, actor, new List<string> { target.Id }) == null;
            }

            // Multi-target actions (Journalist): a candidate is valid when it can be part
            // of at least one selection of the required size, using other base-eligible
            // targets (the handler validates the completed selection).
            var sample = new List<string> { target.Id };
            foreach (var p in _players)
            {
                if (sample.Count >= spec.MaxTargets) break;
                if (p.Id == target.Id) continue;
                if (IsValidTarget(actor, role, spec, null, p)) sample.Add(p.Id);
            }
            if (sample.Count < spec.MinTargets) return false;
            return handler.Validate(this, actor, sample) == null;
        }
    }
}
