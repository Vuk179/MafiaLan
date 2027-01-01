using System;
using System.Collections.Generic;
using System.Linq;

namespace Mafia.Core
{
    /// <summary>One player's submitted night action.</summary>
    public sealed class NightAction
    {
        public string ActorId;
        public List<string> Targets = new List<string>();
    }

    /// <summary>
    /// Base class for night mechanics. The engine handles generic validation
    /// (alive targets, self/team restrictions, target count) and then calls
    /// <see cref="Resolve"/> at dawn in ascending <see cref="NightActionSpec.Order"/>.
    /// </summary>
    public abstract class NightActionHandler
    {
        public abstract NightActionKind Kind { get; }

        /// <summary>Optional extra validation after generic checks. Return null when valid.</summary>
        public virtual string Validate(MafiaGame game, PlayerState actor, IReadOnlyList<string> targets)
        {
            return null;
        }

        public abstract void Resolve(MafiaGame game, IReadOnlyList<NightAction> actions);
    }

    /// <summary>
    /// Doctor protection. Resolves before the kill (order 30 vs 50). The Doctor
    /// may protect themselves, but never on two consecutive nights.
    /// </summary>
    public sealed class ProtectHandler : NightActionHandler
    {
        public override NightActionKind Kind => NightActionKind.Protect;

        public override string Validate(MafiaGame game, PlayerState actor, IReadOnlyList<string> targets)
        {
            if (targets == null || targets.Count != 1) return "Choose exactly one player to protect.";
            if (game != null && actor != null &&
                targets[0] == actor.Id &&
                game.GetLastProtectedTarget(actor.Id) == actor.Id)
            {
                return "You cannot protect yourself two nights in a row.";
            }
            return null;
        }

        public override void Resolve(MafiaGame game, IReadOnlyList<NightAction> actions)
        {
            if (actions == null) return;
            foreach (NightAction action in actions)
            {
                if (action.Targets == null || action.Targets.Count == 0) continue;
                string targetId = action.Targets[0];
                if (!game.IsAlive(targetId)) continue;
                game.ProtectForNight(targetId);
                game.RememberLastProtectedTarget(action.ActorId, targetId);
            }
        }
    }

    /// <summary>
    /// Mafia kill. Every living Mafia member votes; the target with the unique
    /// highest number of votes dies. A tie means nobody dies.
    /// </summary>
    public sealed class KillHandler : NightActionHandler
    {
        public override NightActionKind Kind => NightActionKind.Kill;

        public override void Resolve(MafiaGame game, IReadOnlyList<NightAction> actions)
        {
            if (actions == null || actions.Count == 0) return;

            var counts = new Dictionary<string, int>();
            foreach (var action in actions)
            {
                if (action.Targets == null || action.Targets.Count == 0) continue;
                string target = action.Targets[0];
                if (!game.IsAlive(target)) continue;
                counts.TryGetValue(target, out int current);
                counts[target] = current + 1;
            }
            if (counts.Count == 0) return;

            int best = counts.Values.Max();
            var leaders = counts.Where(kv => kv.Value == best).Select(kv => kv.Key).ToList();
            // A tie means no kill. The engine will announce that nobody died.
            if (leaders.Count != 1) return;

            string victim = leaders[0];
            if (game.IsProtected(victim))
            {
                game.AddSystemFeed("Someone tried to strike in the night, but the target was saved.", "night");
                return;
            }
            game.Eliminate(victim, DeathCause.Night);
        }
    }

    /// <summary>
    /// Detective investigation. Each acting Detective receives a private note
    /// that stays in their notebook for the rest of the game.
    /// </summary>
    public sealed class InvestigateHandler : NightActionHandler
    {
        public override NightActionKind Kind => NightActionKind.Investigate;

        public override void Resolve(MafiaGame game, IReadOnlyList<NightAction> actions)
        {
            if (actions == null) return;
            foreach (NightAction action in actions)
            {
                if (action.Targets == null || action.Targets.Count == 0) continue;
                string targetId = action.Targets[0];
                PlayerState target = game.GetPlayer(targetId);
                PlayerState actor = game.GetPlayer(action.ActorId);
                if (target == null || actor == null) continue;

                string verdict = target.Role.Team == Team.Mafia ? "IS MAFIA" : "is NOT Mafia";
                game.AddPrivateNote(action.ActorId, "Night " + game.DayNumber + ": " + target.Name + " " + verdict + ".");
            }
        }
    }

    /// <summary>
    /// Journalist comparison. The journalist picks two players and, at dawn,
    /// learns whether both fight for the same side (Town vs Mafia; the Lady
    /// counts as Mafia). The answer is a private note like the Detective's.
    /// </summary>
    public sealed class CompareTeamsHandler : NightActionHandler
    {
        public override NightActionKind Kind => NightActionKind.CompareTeams;

        public override string Validate(MafiaGame game, PlayerState actor, IReadOnlyList<string> targets)
        {
            if (targets == null || targets.Count != 2) return "Choose exactly two players to compare.";
            if (targets[0] == targets[1]) return "Choose two different players.";
            return null;
        }

        public override void Resolve(MafiaGame game, IReadOnlyList<NightAction> actions)
        {
            if (actions == null) return;
            foreach (NightAction action in actions)
            {
                if (action.Targets == null || action.Targets.Count < 2) continue;
                PlayerState first = game.GetPlayer(action.Targets[0]);
                PlayerState second = game.GetPlayer(action.Targets[1]);
                if (first == null || second == null) continue;

                bool sameTeam = first.Role.Team == second.Role.Team;
                string verdict = sameTeam ? "are on the same team" : "are NOT on the same team";
                game.AddPrivateNote(action.ActorId,
                    "Night " + game.DayNumber + ": " + first.Name + " and " + second.Name + " " + verdict + ".");
            }
        }
    }

    /// <summary>
    /// Lady's silence. The chosen player cannot talk during the next day.
    /// Resolves after the kill (order 60) so a target who died that night is skipped.
    /// </summary>
    public sealed class SilenceHandler : NightActionHandler
    {
        public override NightActionKind Kind => NightActionKind.Silence;

        public override string Validate(MafiaGame game, PlayerState actor, IReadOnlyList<string> targets)
        {
            if (targets == null || targets.Count != 1) return "Choose exactly one player to silence.";
            return null;
        }

        public override void Resolve(MafiaGame game, IReadOnlyList<NightAction> actions)
        {
            if (actions == null) return;
            foreach (NightAction action in actions)
            {
                if (action.Targets == null || action.Targets.Count == 0) continue;
                PlayerState target = game.GetPlayer(action.Targets[0]);
                if (target == null || !target.IsAlive) continue;
                game.SilenceForDay(target.Id);
                game.AddSystemFeed(target.Name + " has been silenced and cannot talk during the day.", "vote");
            }
        }
    }

    public static class NightActionRegistry
    {
        /// <summary>The single list of mechanics available to roles. Add new handlers here.</summary>
        public static List<NightActionHandler> CreateDefaultHandlers()
        {
            return new List<NightActionHandler>
            {
                new ProtectHandler(),
                new CompareTeamsHandler(),
                new InvestigateHandler(),
                new KillHandler(),
                new SilenceHandler()
            };
        }
    }
}
