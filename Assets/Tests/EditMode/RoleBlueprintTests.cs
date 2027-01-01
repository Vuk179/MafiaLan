using System.Collections.Generic;
using System.Linq;
using Mafia.Core;
using NUnit.Framework;

namespace Mafia.Tests
{
    /// <summary>
    /// Proves the role blueprint: a brand-new role (a Doctor with a protect
    /// mechanic) can be added without touching the engine loop, by supplying
    ///  1) a RoleDefinition with a NightActionSpec, and
    ///  2) a NightActionHandler that implements the mechanic.
    /// This is exactly the recipe documented in docs/ADDING_ROLES.md.
    /// </summary>
    public class RoleBlueprintTests
    {
        // The built-in protection mechanic kind.
        private const NightActionKind ProtectKind = NightActionKind.Protect;

        private sealed class ProtectHandler : NightActionHandler
        {
            public override NightActionKind Kind => ProtectKind;

            public override string Validate(MafiaGame game, PlayerState actor, IReadOnlyList<string> targets)
            {
                if (targets == null || targets.Count != 1) return "Choose exactly one player to protect.";
                return null;
            }

            public override void Resolve(MafiaGame game, IReadOnlyList<NightAction> actions)
            {
                foreach (NightAction action in actions)
                {
                    if (action.Targets != null && action.Targets.Count > 0) game.ProtectForNight(action.Targets[0]);
                }
            }
        }

        private static readonly RoleDefinition DoctorRole = new RoleDefinition(
            "doctor",
            "Doctor",
            "Each night, protect one player from the Mafia. You may protect yourself.",
            Team.Town,
            "#6FD39A",
            new NightActionSpec(
                ProtectKind,
                order: 30, // resolves before Kill (order 50)
                promptTitle: "Choose a player to protect",
                confirmLabel: "PROTECT",
                minTargets: 1,
                maxTargets: 1,
                canTargetSelf: true,
                canTargetDead: false,
                canTargetSameTeam: true,
                kindId: "protect"));

        [Test]
        public void DoctorBlueprint_IsDealtAndProtectsTargetFromMafia()
        {
            // 1) Register the role definition (idempotent if tests rerun).
            RoleCatalog.Register(DoctorRole);
            Assert.AreEqual("doctor", RoleCatalog.Get("doctor").Id);
            Assert.AreEqual(ProtectKind, RoleCatalog.Get("doctor").NightAction.Kind);

            // 2) Build a game with the standard handlers plus the new mechanic.
            var handlers = NightActionRegistry.CreateDefaultHandlers();
            handlers.Add(new ProtectHandler());
            var game = new MafiaGame(handlers);

            // 3) Put the role into the deck for this match.
            game.StartGame(
                Fixtures.Settings(mafia: 1, detective: false),
                Fixtures.Players(5),
                seed: 7,
                extraRoles: new[] { RoleCatalog.Get("doctor") });

            Assert.AreEqual(1, game.Players.Count(p => p.Role.Id == "doctor"));
            Assert.AreEqual(1, game.Players.Count(p => p.Role.Id == "mafia"));
            Assert.AreEqual(3, game.Players.Count(p => p.Role.Id == "citizen"));

            Fixtures.SkipDay(game);
            Assert.AreEqual(GamePhase.Night, game.Phase);

            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            PlayerState doctor = Fixtures.ByRole(game, "doctor");
            PlayerState victim = game.Players.First(p => p.Role.Id == "citizen");

            // The snapshot-driven UI picks up the new prompt without any custom UI code.
            GameSnapshot doctorSnap = game.BuildSnapshot(doctor.Id);
            Assert.IsNotNull(doctorSnap.prompt);
            Assert.AreEqual("protect", doctorSnap.prompt.kind);
            Assert.AreEqual("PROTECT", doctorSnap.prompt.confirmLabel);
            Assert.AreEqual(5, doctorSnap.prompt.targetIds.Length, "The Doctor may protect any living player, including themselves.");

            // The night does not resolve until both the Doctor and the Mafia have acted.
            Assert.IsTrue(game.SubmitNightAction(doctor.Id, new[] { victim.Id }, out string err), err);
            Assert.AreEqual(GamePhase.Night, game.Phase);
            Assert.IsTrue(game.SubmitNightAction(mafia.Id, new[] { victim.Id }, out err), err);

            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.AreEqual(2, game.DayNumber);
            Assert.IsTrue(victim.IsAlive, "The Doctor's protection (order 30) must resolve before the kill (order 50).");
            Assert.AreEqual(5, game.Players.Count(p => p.IsAlive));
            Assert.IsTrue(game.Feed.Any(f => f.Text.Contains("saved")), "Dawn should report that the target was saved.");
        }

        [Test]
        public void DoctorBlueprint_DoesNotSaveSomeoneElse_AndSelfHealIsAllowed()
        {
            RoleCatalog.Register(DoctorRole);
            var handlers = NightActionRegistry.CreateDefaultHandlers();
            handlers.Add(new ProtectHandler());
            var game = new MafiaGame(handlers);
            game.StartGame(
                Fixtures.Settings(mafia: 1, detective: false),
                Fixtures.Players(5),
                seed: 13,
                extraRoles: new[] { RoleCatalog.Get("doctor") });

            Fixtures.SkipDay(game);
            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            PlayerState doctor = Fixtures.ByRole(game, "doctor");
            var citizens = game.Players.Where(p => p.Role.Id == "citizen").ToList();
            PlayerState victim = citizens[0];
            PlayerState other = citizens[1];

            // Doctor protects somebody else; the Mafia hits the victim.
            Assert.IsTrue(game.SubmitNightAction(doctor.Id, new[] { other.Id }, out string err), err);
            Assert.IsTrue(game.SubmitNightAction(mafia.Id, new[] { victim.Id }, out err), err);
            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.IsFalse(victim.IsAlive);
            Assert.IsTrue(other.IsAlive);

            // Next night: the Doctor protects themselves and survives the Mafia.
            Fixtures.SkipDay(game);
            Assert.IsTrue(game.SubmitNightAction(doctor.Id, new[] { doctor.Id }, out err), err);
            Assert.IsTrue(game.SubmitNightAction(mafia.Id, new[] { doctor.Id }, out err), err);
            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.IsTrue(doctor.IsAlive, "CanTargetSelf allows the Doctor to save themselves.");
        }

        [Test]
        public void NightAction_WithoutRegisteredHandler_IsRejectedGracefully()
        {
            // Same role definition, but the host did not supply a ProtectHandler.
            var handlers = NightActionRegistry.CreateDefaultHandlers();
            handlers.RemoveAll(h => h.Kind == ProtectKind);
            var game = new MafiaGame(handlers);
            game.StartGame(
                Fixtures.Settings(mafia: 1, detective: false),
                Fixtures.Players(5),
                seed: 7,
                extraRoles: new[] { RoleCatalog.Get("doctor") });

            Fixtures.SkipDay(game);
            PlayerState doctor = Fixtures.ByRole(game, "doctor");
            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            PlayerState victim = game.Players.First(p => p.Role.Id == "citizen");

            bool ok = game.SubmitNightAction(doctor.Id, new[] { victim.Id }, out string error);
            Assert.IsFalse(ok);
            StringAssert.Contains("not available", error);
            Assert.AreEqual(GamePhase.Night, game.Phase);
        }
    }
}
