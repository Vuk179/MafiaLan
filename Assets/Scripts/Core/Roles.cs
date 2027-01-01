using System;
using System.Collections.Generic;
using System.Linq;

namespace Mafia.Core
{
    /// <summary>
    /// Declarative description of a role's night action. The host validates targets
    /// against this spec and the UI builds its prompt from it, so most new roles
    /// never need custom UI code.
    /// </summary>
    public sealed class NightActionSpec
    {
        public NightActionKind Kind { get; }
        /// <summary>Lower numbers resolve first at dawn. Protection should resolve before kills.</summary>
        public int Order { get; }
        public int MinTargets { get; }
        public int MaxTargets { get; }
        public bool CanTargetSelf { get; }
        public bool CanTargetDead { get; }
        public bool CanTargetSameTeam { get; }
        public string PromptTitle { get; }
        public string ConfirmLabel { get; }
        /// <summary>
        /// Stable lowercase identifier sent to the UI in <c>prompt.kind</c> (for example
        /// "kill", "investigate" or a custom "protect"). Defaults to the enum name.
        /// &lt;/summary&gt;
        public string KindId { get; }

        public NightActionSpec(
            NightActionKind kind,
            int order,
            string promptTitle,
            string confirmLabel,
            int minTargets = 1,
            int maxTargets = 1,
            bool canTargetSelf = false,
            bool canTargetDead = false,
            bool canTargetSameTeam = true,
            string kindId = null)
        {
            Kind = kind;
            Order = order;
            PromptTitle = promptTitle;
            ConfirmLabel = confirmLabel;
            MinTargets = minTargets;
            MaxTargets = maxTargets;
            CanTargetSelf = canTargetSelf;
            CanTargetDead = canTargetDead;
            CanTargetSameTeam = canTargetSameTeam;
            KindId = string.IsNullOrEmpty(kindId) ? kind.ToString().ToLowerInvariant() : kindId;
        }
    }

    /// <summary>
    /// A role is pure data: identity, team and (optionally) a night action.
    /// The mechanic itself lives in a <see cref="NightActionHandler"/> keyed by
    /// <see cref="NightActionSpec.Kind"/>.
    /// </summary>
    public sealed class RoleDefinition
    {
        public string Id { get; }
        public string DisplayName { get; }
        public string Description { get; }
        public Team Team { get; }
        public string ColorHex { get; }
        public NightActionSpec NightAction { get; }

        public bool HasNightAction => NightAction != null;

        public RoleDefinition(string id, string displayName, string description, Team team, string colorHex, NightActionSpec nightAction = null)
        {
            Id = id;
            DisplayName = displayName;
            Description = description;
            Team = team;
            ColorHex = colorHex;
            NightAction = nightAction;
        }
    }

    /// <summary>
    /// Registry of every role that can appear in a game.
    /// To add a role: create its definition and register it in the static constructor.
    /// See docs/ADDING_ROLES.md.
    /// </summary>
    public static class RoleCatalog
    {
        private static readonly Dictionary<string, RoleDefinition> Roles = new Dictionary<string, RoleDefinition>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<RoleDefinition> Ordered = new List<RoleDefinition>();

        public static readonly RoleDefinition Citizen = new RoleDefinition(
            "citizen",
            "Citizen",
            "You have no night power. Talk, listen and use your vote to find the Mafia.",
            Team.Town,
            "#6FCF97");

        public static readonly RoleDefinition Mafia = new RoleDefinition(
            "mafia",
            "Mafia",
            "Each night, the Mafia chooses one player to eliminate. By day, blend in and survive the vote.",
            Team.Mafia,
            "#E5484D",
            new NightActionSpec(
                NightActionKind.Kill,
                order: 50,
                promptTitle: "Choose a player to eliminate",
                confirmLabel: "ELIMINATE",
                canTargetSelf: false,
                canTargetSameTeam: false));

        public static readonly RoleDefinition Detective = new RoleDefinition(
            "detective",
            "Detective",
            "Each night, investigate one player to learn whether they are Mafia.",
            Team.Town,
            "#4DA3FF",
            new NightActionSpec(
                NightActionKind.Investigate,
                order: 40,
                promptTitle: "Choose a player to investigate",
                confirmLabel: "INVESTIGATE",
                canTargetSelf: false,
                canTargetSameTeam: true));

        public static readonly RoleDefinition Doctor = new RoleDefinition(
            "doctor",
            "Doctor",
            "Each night, protect one player from being killed. You may protect yourself, but not two nights in a row.",
            Team.Town,
            "#4FD1C5",
            new NightActionSpec(
                NightActionKind.Protect,
                order: 30,
                promptTitle: "Choose a player to protect",
                confirmLabel: "PROTECT",
                canTargetSelf: true,
                canTargetSameTeam: true,
                kindId: "protect"));

        public static readonly RoleDefinition Journalist = new RoleDefinition(
            "journalist",
            "Journalist",
            "Each night, pick two players to learn whether they are on the same team. The answer arrives at dawn.",
            Team.Town,
            "#F2B84B",
            new NightActionSpec(
                NightActionKind.CompareTeams,
                order: 35,
                promptTitle: "Choose two players to compare",
                confirmLabel: "COMPARE",
                minTargets: 2,
                maxTargets: 2,
                canTargetSelf: false,
                canTargetSameTeam: true,
                kindId: "compare"));

        public static readonly RoleDefinition Lady = new RoleDefinition(
            "lady",
            "Lady",
            "Each night, silence one player for the next day. If the Mafia is eliminated, you take over as Mafia.",
            Team.Mafia,
            "#B983FF",
            new NightActionSpec(
                NightActionKind.Silence,
                order: 60, // after the kill, so a silenced player who died is skipped
                promptTitle: "Choose a player to silence",
                confirmLabel: "SILENCE",
                canTargetSelf: true,
                canTargetSameTeam: true,
                kindId: "silence"));

        static RoleCatalog()
        {
            Register(Citizen);
            Register(Mafia);
            Register(Detective);
            Register(Doctor);
            Register(Journalist);
            Register(Lady);
        }

        public static IReadOnlyList<RoleDefinition> All => Ordered;

        public static RoleDefinition Get(string id)
        {
            if (!string.IsNullOrEmpty(id) && Roles.TryGetValue(id, out RoleDefinition role)) return role;
            return Citizen;
        }

        public static bool TryGet(string id, out RoleDefinition role)
        {
            if (string.IsNullOrEmpty(id))
            {
                role = null;
                return false;
            }
            return Roles.TryGetValue(id, out role);
        }

        /// <summary>Registers a custom role. Useful for tests and future role packs.</summary>
        public static void Register(RoleDefinition role)
        {
            if (role == null) throw new ArgumentNullException(nameof(role));
            if (Roles.ContainsKey(role.Id)) return;
            Roles[role.Id] = role;
            Ordered.Add(role);
        }

        public static string TeamDisplayName(Team team)
        {
            switch (team)
            {
                case Team.Mafia: return "Mafia";
                case Team.Neutral: return "Neutral";
                default: return "Town";
            }
        }

        public static Team ParseTeam(string value)
        {
            if (Enum.TryParse(value, true, out Team team)) return team;
            return Team.Town;
        }
    }
}
