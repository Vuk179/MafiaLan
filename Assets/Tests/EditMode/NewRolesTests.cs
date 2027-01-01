using System;
using System.Collections.Generic;
using System.Linq;
using Mafia.Core;
using NUnit.Framework;
using UnityEngine;

namespace Mafia.Tests
{
    /// <summary>Covers the Doctor, Journalist, Lady and the settings that enable them.</summary>
    public class NewRolesTests
    {
        private sealed class JournalistRun
        {
            public MafiaGame Game;
            public GameSnapshot Snap;
            public string[] Pair;

            public string Note => Snap.notes.Length > 0 ? Snap.notes[Snap.notes.Length - 1] : null;
        }

        private static void Act(MafiaGame game, string actorId, params string[] targets)
        {
            Assert.IsTrue(game.SubmitNightAction(actorId, targets, out string error), error);
        }

        // ------------------------------------------------------------------
        // Catalog and settings
        // ------------------------------------------------------------------

        [Test]
        public void RoleCatalog_ContainsTheThreeNewRoles()
        {
            RoleDefinition doctor = RoleCatalog.Get("doctor");
            Assert.AreEqual("Doctor", doctor.DisplayName);
            Assert.AreEqual(Team.Town, doctor.Team);
            Assert.AreEqual(NightActionKind.Protect, doctor.NightAction.Kind);
            Assert.AreEqual("protect", doctor.NightAction.KindId);
            Assert.IsTrue(doctor.NightAction.CanTargetSelf);
            Assert.IsNotEmpty(doctor.Description);

            RoleDefinition journalist = RoleCatalog.Get("journalist");
            Assert.AreEqual("Journalist", journalist.DisplayName);
            Assert.AreEqual(Team.Town, journalist.Team);
            Assert.AreEqual(NightActionKind.CompareTeams, journalist.NightAction.Kind);
            Assert.AreEqual("compare", journalist.NightAction.KindId);
            Assert.AreEqual(2, journalist.NightAction.MinTargets);
            Assert.AreEqual(2, journalist.NightAction.MaxTargets);
            Assert.IsFalse(journalist.NightAction.CanTargetSelf);
            Assert.IsNotEmpty(journalist.Description);

            RoleDefinition lady = RoleCatalog.Get("lady");
            Assert.AreEqual("Lady", lady.DisplayName);
            Assert.AreEqual(Team.Mafia, lady.Team);
            Assert.AreEqual(NightActionKind.Silence, lady.NightAction.Kind);
            Assert.AreEqual("silence", lady.NightAction.KindId);
            Assert.IsTrue(lady.NightAction.CanTargetSelf);
            Assert.IsTrue(lady.NightAction.CanTargetSameTeam);
            Assert.IsNotEmpty(lady.Description);

            // Distinct role colors.
            var colors = new[] { RoleCatalog.Citizen, RoleCatalog.Mafia, RoleCatalog.Detective, doctor, journalist, lady }
                .Select(r => r.ColorHex).ToList();
            Assert.AreEqual(colors.Count, colors.Distinct().Count());
        }

        [Test]
        public void Settings_DeckDealsNewRolesOnlyWhenEnabled()
        {
            var allOn = Fixtures.Settings(mafia: 1, detective: true, doctor: true, journalist: true, lady: true);
            Assert.IsNull(allOn.ValidateFor(7));
            Assert.AreEqual(5, allOn.SpecialRoleCount());

            var game = new MafiaGame();
            game.StartGame(allOn, Fixtures.Players(7), seed: 5);

            Assert.AreEqual(1, game.Players.Count(p => p.Role.Id == "mafia"));
            Assert.AreEqual(1, game.Players.Count(p => p.Role.Id == "detective"));
            Assert.AreEqual(1, game.Players.Count(p => p.Role.Id == "doctor"));
            Assert.AreEqual(1, game.Players.Count(p => p.Role.Id == "journalist"));
            Assert.AreEqual(1, game.Players.Count(p => p.Role.Id == "lady"));
            Assert.AreEqual(2, game.Players.Count(p => p.Role.Id == "citizen"));

            var classic = new MafiaGame();
            classic.StartGame(Fixtures.Settings(mafia: 1, detective: true), Fixtures.Players(5), seed: 5);
            Assert.AreEqual(1, classic.Players.Count(p => p.Role.Id == "mafia"));
            Assert.AreEqual(1, classic.Players.Count(p => p.Role.Id == "detective"));
            Assert.AreEqual(3, classic.Players.Count(p => p.Role.Id == "citizen"));
            Assert.AreEqual(0, classic.Players.Count(p => p.Role.Id == "doctor" || p.Role.Id == "journalist" || p.Role.Id == "lady"));
        }

        [Test]
        public void Settings_LadyRequiresTheBadTeamToStayMinority()
        {
            var withLady = Fixtures.Settings(mafia: 1, lady: true);
            Assert.IsNotNull(withLady.ValidateFor(4));
            Assert.IsNull(withLady.ValidateFor(5));
            Assert.IsNull(withLady.ValidateFor(6));

            // 2 Mafia + Lady needs 8 players; with 6 players the bad team would be 3 of 6.
            var twoMafiaWithLady = Fixtures.Settings(mafia: 2, lady: true);
            Assert.IsNotNull(twoMafiaWithLady.ValidateFor(6));
            Assert.IsNull(twoMafiaWithLady.ValidateFor(8));

            Assert.AreEqual("Mafia", RoleCatalog.TeamDisplayName(RoleCatalog.Lady.Team));

            GameSettings clamped = Fixtures.Settings(mafia: 0).Clone();
            clamped.Clamp();
            Assert.AreEqual(1, clamped.MafiaCount);
            Assert.IsNull(withLady.ValidateFor(5), "Clamped settings must remain valid.");
        }

        [Test]
        public void Settings_NewFieldsRoundTripThroughJson()
        {
            var settings = new GameSettings
            {
                MafiaCount = 2,
                IncludeDetective = false,
                IncludeDoctor = true,
                IncludeJournalist = true,
                IncludeLady = true,
                RevealEliminatedRoles = true
            };
            var copy = JsonUtility.FromJson<GameSettings>(JsonUtility.ToJson(settings));
            Assert.AreEqual(2, copy.MafiaCount);
            Assert.IsFalse(copy.IncludeDetective);
            Assert.IsTrue(copy.IncludeDoctor);
            Assert.IsTrue(copy.IncludeJournalist);
            Assert.IsTrue(copy.IncludeLady);
            Assert.IsTrue(copy.RevealEliminatedRoles);

            var snap = new GameSnapshot
            {
                phase = "day",
                youSilenced = true,
                players = new[] { new GamePlayerView { id = "p1", name = "Player1", silenced = true } }
            };
            var snapCopy = JsonUtility.FromJson<GameSnapshot>(JsonUtility.ToJson(snap));
            snapCopy.Normalize();
            Assert.IsTrue(snapCopy.youSilenced);
            Assert.AreEqual(1, snapCopy.players.Length);
            Assert.IsTrue(snapCopy.players[0].silenced);
        }

        [Test]
        public void Settings_FormatSummary_ListsNewRoles()
        {
            string summary = new GameSettings
            {
                MafiaCount = 1,
                IncludeDetective = true,
                IncludeDoctor = true,
                IncludeJournalist = false,
                IncludeLady = true,
                RevealEliminatedRoles = false
            }.FormatSummary();
            StringAssert.Contains("Doctor ON", summary);
            StringAssert.Contains("Journalist OFF", summary);
            StringAssert.Contains("Lady ON", summary);
            StringAssert.Contains("hidden", summary);
        }

        // ------------------------------------------------------------------
        // Doctor
        // ------------------------------------------------------------------

        [Test]
        public void Doctor_ProtectsChosenPlayerFromTheNightKill()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, doctor: true), Fixtures.Players(5), seed: 11);
            Assert.AreEqual(1, game.Players.Count(p => p.Role.Id == "doctor"));

            Fixtures.SkipDay(game);
            Assert.AreEqual(GamePhase.Night, game.Phase);
            PlayerState doctor = Fixtures.ByRole(game, "doctor");
            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            PlayerState victim = game.Players.First(p => p.Role.Id == "citizen");

            GameSnapshot doctorSnap = game.BuildSnapshot(doctor.Id);
            Assert.IsNotNull(doctorSnap.prompt);
            Assert.AreEqual("protect", doctorSnap.prompt.kind);
            Assert.AreEqual("PROTECT", doctorSnap.prompt.confirmLabel);
            Assert.AreEqual(1, doctorSnap.prompt.minTargets);
            Assert.AreEqual(1, doctorSnap.prompt.maxTargets);
            Assert.AreEqual(5, doctorSnap.prompt.targetIds.Length);
            CollectionAssert.Contains(doctorSnap.prompt.targetIds, doctor.Id);
            CollectionAssert.Contains(doctorSnap.prompt.targetIds, victim.Id);

            Act(game, doctor.Id, victim.Id);
            Assert.AreEqual(GamePhase.Night, game.Phase, "The night waits for the Mafia too.");
            Act(game, mafia.Id, victim.Id);

            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.AreEqual(2, game.DayNumber);
            Assert.IsTrue(victim.IsAlive, "The protected target survives the Mafia attack.");
            Assert.AreEqual(5, game.Players.Count(p => p.IsAlive));
            Assert.IsTrue(game.Feed.Any(f => f.Text.Contains("saved")));
        }

        [Test]
        public void Doctor_CannotProtectSelfTwoNightsInARow()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, doctor: true), Fixtures.Players(5), seed: 12);
            PlayerState doctor = Fixtures.ByRole(game, "doctor");
            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            var citizens = game.Players.Where(p => p.Role.Id == "citizen").ToList();
            PlayerState firstVictim = citizens[0];
            PlayerState secondVictim = citizens[1];
            PlayerState thirdVictim = citizens[2];

            // Night 1: the Doctor saves themselves; an unprotected Citizen dies.
            Fixtures.SkipDay(game);
            Act(game, doctor.Id, doctor.Id);
            Act(game, mafia.Id, firstVictim.Id);
            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.IsTrue(doctor.IsAlive);
            Assert.IsFalse(firstVictim.IsAlive);

            // Night 2: self-protection is no longer offered and is rejected by the engine.
            Fixtures.SkipDay(game);
            Assert.AreEqual(GamePhase.Night, game.Phase);
            GameSnapshot nightTwo = game.BuildSnapshot(doctor.Id);
            Assert.IsNotNull(nightTwo.prompt);
            CollectionAssert.DoesNotContain(nightTwo.prompt.targetIds, doctor.Id);
            Assert.AreEqual(3, nightTwo.prompt.targetIds.Length);
            Assert.IsFalse(game.SubmitNightAction(doctor.Id, new[] { doctor.Id }, out string error));
            StringAssert.Contains("two nights in a row", error);

            Act(game, doctor.Id, secondVictim.Id);
            Act(game, mafia.Id, thirdVictim.Id);
            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.IsFalse(thirdVictim.IsAlive);
            Assert.IsTrue(doctor.IsAlive);

            // Night 3: after a night of protecting someone else, self-protection is allowed again.
            Fixtures.SkipDay(game);
            Assert.AreEqual(GamePhase.Night, game.Phase);
            GameSnapshot nightThree = game.BuildSnapshot(doctor.Id);
            CollectionAssert.Contains(nightThree.prompt.targetIds, doctor.Id);
            Act(game, doctor.Id, doctor.Id);
            Act(game, mafia.Id, doctor.Id);
            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.IsTrue(doctor.IsAlive, "The Doctor survives after skipping a night of self-protection.");
        }

        [Test]
        public void Doctor_MayProtectTheSameOtherPlayerOnConsecutiveNights()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, doctor: true), Fixtures.Players(5), seed: 13);
            PlayerState doctor = Fixtures.ByRole(game, "doctor");
            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            PlayerState patient = game.Players.First(p => p.Role.Id == "citizen");

            Fixtures.SkipDay(game);
            Act(game, doctor.Id, patient.Id);
            Act(game, mafia.Id, patient.Id);
            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.IsTrue(patient.IsAlive);

            Fixtures.SkipDay(game);
            GameSnapshot nightTwo = game.BuildSnapshot(doctor.Id);
            CollectionAssert.Contains(nightTwo.prompt.targetIds, patient.Id);
            Act(game, doctor.Id, patient.Id);
            Act(game, mafia.Id, patient.Id);
            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.IsTrue(patient.IsAlive, "Only self-protection cannot repeat on consecutive nights.");
        }

        // ------------------------------------------------------------------
        // Journalist
        // ------------------------------------------------------------------

        private static JournalistRun ResolveJournalistNight(GameSettings settings, int playerCount, int seed, Func<MafiaGame, string[]> pairSelector)
        {
            var game = new MafiaGame();
            game.StartGame(settings, Fixtures.Players(playerCount), seed);
            Fixtures.SkipDay(game);
            PlayerState journalist = Fixtures.ByRole(game, "journalist");
            string[] pair = pairSelector(game);

            GameSnapshot before = game.BuildSnapshot(journalist.Id);
            Assert.IsNotNull(before.prompt);
            Assert.AreEqual("compare", before.prompt.kind);
            Assert.AreEqual("COMPARE", before.prompt.confirmLabel);
            Assert.AreEqual(2, before.prompt.minTargets);
            Assert.AreEqual(2, before.prompt.maxTargets);
            CollectionAssert.DoesNotContain(before.prompt.targetIds, journalist.Id, "The Journalist cannot compare themselves.");
            Assert.AreEqual(0, before.notes.Length, "Nothing is known before the night resolves.");

            // The Journalist must pick two different players, neither of them self.
            Assert.IsFalse(game.SubmitNightAction(journalist.Id, new[] { pair[0] }, out string error));
            StringAssert.Contains("exactly 2", error);
            Assert.IsFalse(game.SubmitNightAction(journalist.Id, new[] { journalist.Id, pair[0] }, out error));
            StringAssert.Contains("yourself", error);

            Act(game, journalist.Id, pair);
            if (game.Phase == GamePhase.Night)
            {
                Assert.AreEqual(0, game.BuildSnapshot(journalist.Id).notes.Length, "The answer stays hidden until dawn.");
            }

            foreach (PlayerState mafia in game.Players.Where(p => p.IsAlive && p.Role.Id == "mafia").ToList())
            {
                PlayerState victim = game.Players.First(p => p.IsAlive && p.Role.Id == "citizen" && p.Id != pair[0] && p.Id != pair[1]);
                Act(game, mafia.Id, victim.Id);
            }
            if (game.Phase == GamePhase.Night)
            {
                foreach (PlayerState lady in game.Players.Where(p => p.IsAlive && p.Role.Id == "lady").ToList())
                {
                    Act(game, lady.Id, pair[0]);
                }
            }

            Assert.AreEqual(GamePhase.Day, game.Phase, "The night ends once every night role has acted.");
            Assert.AreEqual(2, game.DayNumber);

            GameSnapshot snap = game.BuildSnapshot(journalist.Id);
            Assert.IsFalse(snap.feed.Any(f => f.text.Contains("same team")), "The comparison result is private.");
            PlayerState other = game.Players.First(p => p.IsAlive && p.Id != journalist.Id);
            Assert.AreEqual(0, game.BuildSnapshot(other.Id).notes.Length, "Only the Journalist sees the note.");

            return new JournalistRun { Game = game, Snap = snap, Pair = pair };
        }

        [Test]
        public void Journalist_ReportsSameTeam()
        {
            JournalistRun run = ResolveJournalistNight(
                Fixtures.Settings(mafia: 1, journalist: true), 5, 21,
                g =>
                {
                    var citizens = g.Players.Where(p => p.Role.Id == "citizen").ToList();
                    return new[] { citizens[0].Id, citizens[1].Id };
                });

            string first = run.Game.GetPlayer(run.Pair[0]).Name;
            string second = run.Game.GetPlayer(run.Pair[1]).Name;
            Assert.AreEqual("Night 1: " + first + " and " + second + " are on the same team.", run.Note);
        }

        [Test]
        public void Journalist_ReportsDifferentTeams()
        {
            JournalistRun run = ResolveJournalistNight(
                Fixtures.Settings(mafia: 1, journalist: true), 5, 22,
                g => new[] { Fixtures.ByRole(g, "mafia").Id, g.Players.First(p => p.Role.Id == "citizen").Id });

            string mafiaName = run.Game.GetPlayer(run.Pair[0]).Name;
            string citizenName = run.Game.GetPlayer(run.Pair[1]).Name;
            Assert.AreEqual("Night 1: " + mafiaName + " and " + citizenName + " are NOT on the same team.", run.Note);
        }

        [Test]
        public void Journalist_TreatsLadyAsBadTeam()
        {
            // Mafia + Lady are on the same (bad) team.
            JournalistRun same = ResolveJournalistNight(
                Fixtures.Settings(mafia: 1, journalist: true, lady: true), 6, 23,
                g => new[] { Fixtures.ByRole(g, "mafia").Id, Fixtures.ByRole(g, "lady").Id });

            string mafiaName = same.Game.GetPlayer(same.Pair[0]).Name;
            string ladyName = same.Game.GetPlayer(same.Pair[1]).Name;
            Assert.AreEqual("Night 1: " + mafiaName + " and " + ladyName + " are on the same team.", same.Note);

            // Lady + Citizen are on different teams.
            JournalistRun different = ResolveJournalistNight(
                Fixtures.Settings(mafia: 1, journalist: true, lady: true), 6, 24,
                g => new[] { Fixtures.ByRole(g, "lady").Id, g.Players.First(p => p.Role.Id == "citizen").Id });

            string ladyName2 = different.Game.GetPlayer(different.Pair[0]).Name;
            string citizenName = different.Game.GetPlayer(different.Pair[1]).Name;
            Assert.AreEqual("Night 1: " + ladyName2 + " and " + citizenName + " are NOT on the same team.", different.Note);
        }

        // ------------------------------------------------------------------
        // Lady
        // ------------------------------------------------------------------

        [Test]
        public void Lady_SilencesTargetForExactlyTheNextDay()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, lady: true), Fixtures.Players(5), seed: 31);
            Assert.AreEqual(1, game.Players.Count(p => p.Role.Id == "lady"));
            PlayerState lady = Fixtures.ByRole(game, "lady");
            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            var citizens = game.Players.Where(p => p.Role.Id == "citizen").ToList();
            PlayerState silenced = citizens[0];
            PlayerState victim = citizens[1];
            PlayerState bystander = citizens[2];

            Fixtures.SkipDay(game);
            Assert.AreEqual(GamePhase.Night, game.Phase);

            GameSnapshot ladySnap = game.BuildSnapshot(lady.Id);
            Assert.IsNotNull(ladySnap.prompt);
            Assert.AreEqual("silence", ladySnap.prompt.kind);
            Assert.AreEqual("SILENCE", ladySnap.prompt.confirmLabel);
            Assert.AreEqual(1, ladySnap.prompt.minTargets);
            Assert.AreEqual(1, ladySnap.prompt.maxTargets);
            Assert.AreEqual(5, ladySnap.prompt.targetIds.Length, "The Lady may silence anyone, including herself and the Mafia.");
            CollectionAssert.Contains(ladySnap.prompt.targetIds, lady.Id);
            CollectionAssert.Contains(ladySnap.prompt.targetIds, mafia.Id);
            CollectionAssert.Contains(ladySnap.prompt.targetIds, silenced.Id);

            Act(game, lady.Id, silenced.Id);
            Assert.AreEqual(GamePhase.Night, game.Phase, "The night waits for the Mafia too.");
            Act(game, mafia.Id, victim.Id);

            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.AreEqual(2, game.DayNumber);
            Assert.IsFalse(victim.IsAlive);
            Assert.IsTrue(silenced.IsAlive);

            GameSnapshot silencedSnap = game.BuildSnapshot(silenced.Id);
            Assert.IsTrue(silencedSnap.youSilenced);
            Assert.IsTrue(silencedSnap.players.Single(p => p.id == silenced.Id).silenced);
            Assert.IsFalse(silencedSnap.players.Single(p => p.id == lady.Id).silenced);

            GameSnapshot bystanderSnap = game.BuildSnapshot(bystander.Id);
            Assert.IsFalse(bystanderSnap.youSilenced);
            Assert.IsTrue(bystanderSnap.players.Single(p => p.id == silenced.Id).silenced, "Everyone can see who is silenced.");
            Assert.IsFalse(bystanderSnap.players.Single(p => p.id == victim.Id).silenced, "Dead players are not marked as silenced.");
            Assert.IsTrue(game.Feed.Any(f => f.Text == silenced.Name + " has been silenced and cannot talk during the day."));

            // Silence stops talking, not voting: the silenced player can still vote.
            Assert.IsTrue(game.SubmitVote(silenced.Id, GameConstants.SkipVote, out string voteError), voteError);
            Assert.AreEqual(GamePhase.Day, game.Phase);

            // Ending the day lifts the silence when night falls.
            Fixtures.SkipDay(game);
            Assert.AreEqual(GamePhase.Night, game.Phase);
            Assert.IsFalse(silenced.IsSilenced, "The silence expires after that one day.");
            GameSnapshot nightTwo = game.BuildSnapshot(silenced.Id);
            Assert.IsFalse(nightTwo.youSilenced);
            Assert.IsFalse(nightTwo.players.Any(p => p.silenced));
            Assert.IsFalse(game.BuildSnapshot(bystander.Id).players.Any(p => p.silenced));

            // Night 2: the Lady silences someone else while the Mafia kills the previously silenced player.
            Act(game, lady.Id, bystander.Id);
            Assert.AreEqual(GamePhase.Night, game.Phase);
            Act(game, mafia.Id, silenced.Id);
            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.AreEqual(3, game.DayNumber);
            Assert.IsFalse(silenced.IsAlive);

            GameSnapshot bystanderSnap2 = game.BuildSnapshot(bystander.Id);
            Assert.IsTrue(bystanderSnap2.youSilenced);
            Assert.IsFalse(game.BuildSnapshot(silenced.Id).youSilenced);
            Assert.IsFalse(game.BuildSnapshot(silenced.Id).players.Single(p => p.id == silenced.Id).silenced);
            Assert.IsTrue(game.BuildSnapshot(lady.Id).players.Single(p => p.id == bystander.Id).silenced);
        }

        [Test]
        public void Lady_SilencingTheMafiaKillTargetIsSkipped()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, lady: true), Fixtures.Players(5), seed: 32);
            PlayerState lady = Fixtures.ByRole(game, "lady");
            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            PlayerState target = game.Players.First(p => p.Role.Id == "citizen");

            Fixtures.SkipDay(game);
            Act(game, lady.Id, target.Id);
            Act(game, mafia.Id, target.Id);

            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.IsFalse(target.IsAlive);
            Assert.IsFalse(game.Feed.Any(f => f.Text.Contains("has been silenced")), "A dead target is not announced as silenced.");
            foreach (PlayerState p in game.Players.Where(p => p.IsConnected))
            {
                GameSnapshot snap = game.BuildSnapshot(p.Id);
                Assert.IsFalse(snap.youSilenced);
                Assert.IsFalse(snap.players.Any(x => x.silenced));
            }
        }

        [Test]
        public void Lady_IsBadTeamForInfo_AndTakesOverAsMafiaWhenTheMafiaIsVotedOut()
        {
            // 5 players: 1 Mafia, Lady and 3 Citizens.
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, lady: true), Fixtures.Players(5), seed: 33);
            PlayerState lady = Fixtures.ByRole(game, "lady");
            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            var citizens = game.Players.Where(p => p.Role.Id == "citizen").ToList();

            // Teammates see each other; Lady's team is Mafia for information roles.
            GameSnapshot mafiaSnap = game.BuildSnapshot(mafia.Id);
            Assert.AreEqual(1, mafiaSnap.teammateIds.Length);
            Assert.AreEqual(lady.Id, mafiaSnap.teammateIds[0]);
            Assert.IsTrue(mafiaSnap.players.Single(p => p.id == lady.Id).isMafiaTeammate);

            GameSnapshot ladySnap = game.BuildSnapshot(lady.Id);
            Assert.AreEqual("Mafia", ladySnap.youTeam);
            Assert.AreEqual(1, ladySnap.teammateIds.Length);
            Assert.AreEqual(mafia.Id, ladySnap.teammateIds[0]);
            Assert.IsTrue(ladySnap.players.Single(p => p.id == mafia.Id).isMafiaTeammate);

            // Night 1: one Citizen dies. With a killer at 1 vs 3 others the game continues.
            Fixtures.SkipDay(game);
            Act(game, mafia.Id, citizens[0].Id);
            Act(game, lady.Id, citizens[0].Id);
            Assert.AreEqual(GamePhase.Day, game.Phase, "The Lady is not a killer while a Mafia is still alive.");
            Assert.AreEqual(2, game.DayNumber);
            Assert.AreEqual(1, game.Players.Count(p => p.Role.Id == "mafia" && p.IsAlive));
            Assert.IsTrue(lady.IsAlive);

            // Day 2: the town votes out the Mafia while the Lady is still alive.
            Assert.IsTrue(game.SubmitVote(citizens[1].Id, mafia.Id, out string error), error);
            Assert.IsTrue(game.SubmitVote(citizens[2].Id, mafia.Id, out error), error);
            Assert.IsTrue(game.SubmitVote(mafia.Id, citizens[1].Id, out error), error);
            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.IsTrue(game.SubmitVote(lady.Id, GameConstants.SkipVote, out error), error);

            // The Lady converts into Mafia; with 1 killer against 2 others the game goes on.
            Assert.AreEqual(GamePhase.Night, game.Phase, "The Lady takes over instead of the town winning.");
            Assert.AreEqual(2, game.DayNumber);
            Assert.IsFalse(mafia.IsAlive);
            Assert.IsTrue(lady.IsAlive);
            Assert.AreEqual("mafia", lady.RoleId, "The living Lady becomes Mafia.");
            Assert.AreEqual(Team.Mafia, lady.Role.Team);
            Assert.IsTrue(game.Feed.Any(f => f.Text.Contains("Lady takes over")), "The takeover is announced.");

            // The promoted Lady now has the night kill, counts as a killer and is a lone Mafia.
            GameSnapshot promoted = game.BuildSnapshot(lady.Id);
            Assert.AreEqual("mafia", promoted.youRoleId);
            Assert.AreEqual("Mafia", promoted.youRoleName);
            Assert.AreEqual(1, promoted.teammateIds.Length);
            Assert.AreEqual(mafia.Id, promoted.teammateIds[0], "She still remembers her fallen teammate.");
            Assert.IsNotNull(promoted.prompt);
            Assert.AreEqual("kill", promoted.prompt.kind);
            Assert.AreEqual(2, promoted.prompt.targetIds.Length, "She can kill either living Citizen, not herself.");
            CollectionAssert.DoesNotContain(promoted.prompt.targetIds, lady.Id);
            CollectionAssert.Contains(promoted.prompt.targetIds, citizens[1].Id);
            CollectionAssert.Contains(promoted.prompt.targetIds, citizens[2].Id);
            Assert.IsNull(game.BuildSnapshot(citizens[1].Id).prompt, "Citizens have no night action prompt.");

            // Night 2: the new Mafia kills a Citizen -> 1 killer vs 1 other -> Mafia wins.
            Act(game, lady.Id, citizens[1].Id);
            Assert.AreEqual(GamePhase.GameOver, game.Phase);
            Assert.AreEqual("mafia", game.WinnerTeam);
            Assert.IsTrue(lady.IsAlive);
            Assert.IsFalse(citizens[1].IsAlive);

            GameSnapshot over = game.BuildSnapshot(lady.Id);
            Assert.AreEqual("mafia", over.gameOver.winner);
            Assert.AreEqual("Mafia", over.gameOver.reveals.Single(r => r.name == lady.Name).team);
        }

        [Test]
        public void PromotedLady_CanStillBeVotedOutByTheTown()
        {
            // Day 1: the town votes out the Mafia straight away, promoting the Lady.
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, lady: true), Fixtures.Players(5), seed: 35);
            PlayerState lady = Fixtures.ByRole(game, "lady");
            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            var citizens = game.Players.Where(p => p.Role.Id == "citizen").ToList();

            foreach (PlayerState c in citizens) Assert.IsTrue(game.SubmitVote(c.Id, mafia.Id, out string voteError), voteError);
            Assert.IsTrue(game.SubmitVote(mafia.Id, citizens[0].Id, out string error), error);
            Assert.IsTrue(game.SubmitVote(lady.Id, GameConstants.SkipVote, out error), error);

            Assert.AreEqual(GamePhase.Night, game.Phase);
            Assert.AreEqual("mafia", lady.RoleId);
            Assert.AreEqual(1, game.DayNumber);

            // Night 1: the promoted Lady kills one Citizen; 1 killer vs 2 others -> Day 2.
            Act(game, lady.Id, citizens[0].Id);
            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.AreEqual(2, game.DayNumber);

            // Day 2: the town votes out the promoted Lady -> no killer remains -> town wins.
            Assert.IsTrue(game.SubmitVote(citizens[1].Id, lady.Id, out error), error);
            Assert.IsTrue(game.SubmitVote(citizens[2].Id, lady.Id, out error), error);
            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.IsTrue(game.SubmitVote(lady.Id, citizens[1].Id, out error), error);

            Assert.AreEqual(GamePhase.GameOver, game.Phase);
            Assert.AreEqual("town", game.WinnerTeam);
            Assert.IsFalse(lady.IsAlive);
        }

        [Test]
        public void MafiaWinsWhenKillersReachParity()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, lady: true), Fixtures.Players(5), seed: 34);
            PlayerState lady = Fixtures.ByRole(game, "lady");
            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            var citizens = game.Players.Where(p => p.Role.Id == "citizen").ToList();

            // Night 1: one Citizen is killed, one is silenced.
            Fixtures.SkipDay(game);
            Act(game, mafia.Id, citizens[0].Id);
            Act(game, lady.Id, citizens[1].Id);
            Assert.AreEqual(GamePhase.Day, game.Phase);

            // Day 2: the town eliminates a Citizen.
            Assert.IsTrue(game.SubmitVote(citizens[1].Id, citizens[2].Id, out string error), error);
            Assert.IsTrue(game.SubmitVote(citizens[2].Id, citizens[1].Id, out error), error);
            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.IsTrue(game.SubmitVote(mafia.Id, citizens[1].Id, out error), error);
            Assert.AreEqual(GamePhase.Day, game.Phase, "Still 1 killer against 2 others.");
            Assert.IsTrue(game.SubmitVote(lady.Id, citizens[1].Id, out error), error);

            Assert.AreEqual(GamePhase.Night, game.Phase, "After the mis-elimination: 1 killer vs Lady + 1 Citizen, so the game goes on.");
            Assert.AreEqual(2, game.DayNumber);
            Assert.IsFalse(citizens[1].IsAlive);

            // Night 2: the last other non-killer dies -> 1 killer vs 1 other -> Mafia wins.
            Act(game, lady.Id, mafia.Id);
            Assert.AreEqual(GamePhase.Night, game.Phase);
            Act(game, mafia.Id, citizens[2].Id);

            Assert.AreEqual(GamePhase.GameOver, game.Phase);
            Assert.AreEqual("mafia", game.WinnerTeam);
            Assert.IsTrue(mafia.IsAlive);
            Assert.IsTrue(lady.IsAlive);
            Assert.IsFalse(citizens[2].IsAlive);

            GameSnapshot over = game.BuildSnapshot(mafia.Id);
            Assert.AreEqual("mafia", over.gameOver.winner);
            Assert.AreEqual("MAFIA WINS", over.gameOver.title);
        }
    }
}
