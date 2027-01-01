using System;
using System.Collections.Generic;
using System.Linq;
using Mafia.Core;
using NUnit.Framework;

namespace Mafia.Tests
{
    public class CoreRulesTests
    {
        // ------------------------------------------------------------------
        // Setup & role dealing
        // ------------------------------------------------------------------

        [Test]
        public void StartGame_ClassicTrio_DealsOneMafiaOneDetectiveRestCitizens()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, detective: true), Fixtures.Players(6), seed: 42);

            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.AreEqual(1, game.DayNumber);
            Assert.AreEqual(6, game.Players.Count);
            Assert.AreEqual(1, game.Players.Count(p => p.Role.Id == "mafia"));
            Assert.AreEqual(1, game.Players.Count(p => p.Role.Id == "detective"));
            Assert.AreEqual(4, game.Players.Count(p => p.Role.Id == "citizen"));
            Assert.IsTrue(game.Players.All(p => p.IsAlive && p.IsConnected));
            Assert.IsTrue(game.Players[0].IsHost);
        }

        [Test]
        public void StartGame_TwoMafiaNoDetective_DealsCorrectCounts()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 2, detective: false), Fixtures.Players(7), seed: 3);

            Assert.AreEqual(2, game.Players.Count(p => p.Role.Id == "mafia"));
            Assert.AreEqual(0, game.Players.Count(p => p.Role.Id == "detective"));
            Assert.AreEqual(5, game.Players.Count(p => p.Role.Id == "citizen"));
        }

        [Test]
        public void StartGame_InvalidPlayerCountOrMafiaCount_Throws()
        {
            var game = new MafiaGame();
            Assert.Throws<InvalidOperationException>(() =>
                game.StartGame(Fixtures.Settings(mafia: 1), Fixtures.Players(3)));
            Assert.Throws<InvalidOperationException>(() =>
                game.StartGame(Fixtures.Settings(mafia: 2), Fixtures.Players(4)));
            Assert.Throws<InvalidOperationException>(() =>
                game.StartGame(Fixtures.Settings(mafia: 3), Fixtures.Players(6)));
        }

        [Test]
        public void StartGame_DuplicatePlayerIds_AreRejected()
        {
            var game = new MafiaGame();
            var players = new List<PlayerState>
            {
                new PlayerState { Id = "same", Name = "A" },
                new PlayerState { Id = "same", Name = "B" },
                new PlayerState { Id = "p3", Name = "C" },
                new PlayerState { Id = "p4", Name = "D" }
            };
            Assert.Throws<ArgumentException>(() => game.StartGame(Fixtures.Settings(), players));
        }

        [Test]
        public void RoleCatalog_ExposesClassicTrioAndSupportsRegistration()
        {
            Assert.AreEqual("Citizen", RoleCatalog.Get("citizen").DisplayName);
            Assert.AreEqual("Mafia", RoleCatalog.Get("MAFIA").DisplayName);
            Assert.AreEqual(Team.Mafia, RoleCatalog.Get("mafia").Team);
            Assert.AreEqual(Team.Town, RoleCatalog.Get("detective").Team);
            Assert.IsNotNull(RoleCatalog.Mafia.NightAction);
            Assert.IsTrue(RoleCatalog.Citizen.NightAction == null);
            Assert.AreEqual("citizen", RoleCatalog.Get("does-not-exist").Id);
        }

        // ------------------------------------------------------------------
        // Day phase
        // ------------------------------------------------------------------

        [Test]
        public void Day_PluralityVote_EliminatesTarget_AndStartsNight()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, detective: false, reveal: true), Fixtures.Players(6), seed: 5);

            PlayerState target = game.Players.First(p => p.Role.Id == "citizen");

            // Three votes on the target, one on somebody else, two skips.
            var voters = game.Players.Where(p => p.Id != target.Id && p.Role.Id == "citizen").ToList();
            Assert.IsTrue(game.SubmitVote(voters[0].Id, target.Id, out string err), err);
            Assert.IsTrue(game.SubmitVote(voters[1].Id, target.Id, out err), err);
            Assert.IsTrue(game.SubmitVote(voters[2].Id, target.Id, out err), err);
            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            Assert.IsTrue(game.SubmitVote(mafia.Id, voters[0].Id, out err), err);
            Assert.IsTrue(game.SubmitVote(target.Id, GameConstants.SkipVote, out err), err);
            Assert.AreEqual(GamePhase.Day, game.Phase, "Vote should not resolve until the last living player votes.");

            Assert.IsTrue(game.SubmitVote(voters[3].Id, GameConstants.SkipVote, out err), err);

            Assert.AreEqual(GamePhase.Night, game.Phase);
            Assert.AreEqual(1, game.DayNumber);
            Assert.IsFalse(target.IsAlive);
            Assert.AreEqual(5, game.Players.Count(p => p.IsAlive));
            Assert.IsTrue(game.Feed.Any(f => f.Text.Contains(target.Name) && f.Text.Contains("eliminated by the town vote")));
            Assert.IsTrue(game.Feed.Any(f => f.Text.Contains("Their role was Citizen")), "RevealEliminatedRoles should add the role to the feed.");
            Assert.IsTrue(game.Players.All(p => p.VoteChoice == null), "Votes are cleared after resolution.");
        }

        [Test]
        public void Day_TieVote_EliminatesNobody()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, detective: false), Fixtures.Players(6), seed: 5);

            var p = game.Players;
            Assert.IsTrue(game.SubmitVote(p[0].Id, p[1].Id, out string err), err);
            Assert.IsTrue(game.SubmitVote(p[1].Id, p[0].Id, out err), err);
            Assert.IsTrue(game.SubmitVote(p[2].Id, p[3].Id, out err), err);
            Assert.IsTrue(game.SubmitVote(p[3].Id, p[2].Id, out err), err);
            Assert.IsTrue(game.SubmitVote(p[4].Id, GameConstants.SkipVote, out err), err);
            Assert.IsTrue(game.SubmitVote(p[5].Id, GameConstants.SkipVote, out err), err);

            Assert.AreEqual(GamePhase.Night, game.Phase);
            Assert.AreEqual(6, game.Players.Count(x => x.IsAlive));
            Assert.IsTrue(game.Feed.Any(f => f.Text.Contains("No one was eliminated")));
        }

        [Test]
        public void Day_SkipMatchingTopVote_EliminatesNobody()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, detective: false), Fixtures.Players(6), seed: 5);

            var p = game.Players;
            // 3 votes on p[0], 3 skips (p[0] included) -> skip matches the top tally.
            Assert.IsTrue(game.SubmitVote(p[1].Id, p[0].Id, out string err), err);
            Assert.IsTrue(game.SubmitVote(p[2].Id, p[0].Id, out err), err);
            Assert.IsTrue(game.SubmitVote(p[3].Id, p[0].Id, out err), err);
            Assert.IsTrue(game.SubmitVote(p[0].Id, GameConstants.SkipVote, out err), err);
            Assert.IsTrue(game.SubmitVote(p[4].Id, GameConstants.SkipVote, out err), err);
            Assert.IsTrue(game.SubmitVote(p[5].Id, GameConstants.SkipVote, out err), err);

            Assert.AreEqual(GamePhase.Night, game.Phase);
            Assert.IsTrue(game.Players.All(x => x.IsAlive));
        }

        [Test]
        public void Day_VoteChanges_AreAllowedUntilDayEnds_AndAllVotesResolve()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, detective: false), Fixtures.Players(4), seed: 11);

            var p = game.Players;
            Assert.IsTrue(game.SubmitVote(p[0].Id, p[1].Id, out string err), err);
            Assert.AreEqual(p[1].Id, p[0].VoteChoice);
            Assert.IsTrue(game.SubmitVote(p[0].Id, p[2].Id, out err), err);
            Assert.AreEqual(p[2].Id, p[0].VoteChoice);
            Assert.AreEqual(GamePhase.Day, game.Phase);

            // Changing to skip lets a citizen survive a 1-1 scenario; just verify the state.
            Assert.IsTrue(game.SubmitVote(p[0].Id, GameConstants.SkipVote, out err), err);
            Assert.AreEqual(GameConstants.SkipVote, p[0].VoteChoice);
        }

        [Test]
        public void Day_InvalidVotes_AreRejected()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, detective: false), Fixtures.Players(6), seed: 5);
            var p = game.Players;

            Assert.IsFalse(game.SubmitVote(p[0].Id, p[0].Id, out string error));
            Assert.IsTrue(error.Contains("yourself"), error);
            Assert.IsFalse(game.SubmitVote(p[0].Id, "nobody", out error));
            Assert.IsTrue(error.Contains("does not exist"), error);
            Assert.IsFalse(game.SubmitVote(p[0].Id, "", out error));
            Assert.IsFalse(game.SubmitVote("ghost", p[1].Id, out error));
            Assert.IsTrue(error.Contains("not part of this game"), error);

            // A disconnected player cannot vote.
            game.SetConnected(p[0].Id, false);
            Assert.IsFalse(game.SubmitVote(p[0].Id, p[1].Id, out error));
            Assert.IsTrue(error.Contains("disconnected"), error);
            game.SetConnected(p[0].Id, true);

            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.IsTrue(game.Players.All(x => x.VoteChoice == null));
        }

        [Test]
        public void Day_DisconnectedPlayer_DoesNotBlockResolution_AndLosesVote()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, detective: false), Fixtures.Players(6), seed: 5);
            var p = game.Players;
            PlayerState target = p.First(x => x.Role.Id == "citizen" && x.Id != p[0].Id && x.Id != p[1].Id && x.Id != p[2].Id);

            Assert.IsTrue(game.SubmitVote(p[0].Id, target.Id, out string err), err);
            Assert.IsTrue(game.SubmitVote(p[1].Id, target.Id, out err), err);
            Assert.IsTrue(game.SubmitVote(p[2].Id, target.Id, out err), err);
            Assert.AreEqual(GamePhase.Day, game.Phase);

            // p[0] disconnects: their vote must be cleared, and the day must stay open.
            game.SetConnected(p[0].Id, false);
            Assert.IsNull(p[0].VoteChoice);
            Assert.IsTrue(game.Feed.Any(f => f.Text.Contains("disconnected")));
            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.AreEqual(2, game.Players.Count(x => x.IsAlive && x.VoteChoice == target.Id), "The disconnected player's vote no longer counts.");

            // Remaining connected players: p[1..5]. p[1] keeps the vote on target; the rest either
            // pile onto the target or (the target itself) skip. The day resolves on the last of them.
            foreach (PlayerState voter in p.Where(x => x.IsAlive && x.IsConnected && x.Id != p[1].Id).ToList())
            {
                if (game.Phase != GamePhase.Day) break;
                string choice = voter.Id == target.Id ? GameConstants.SkipVote : target.Id;
                Assert.IsTrue(game.SubmitVote(voter.Id, choice, out err), err);
            }

            Assert.AreEqual(GamePhase.Night, game.Phase, "Only the connected players need to vote.");
            Assert.IsFalse(target.IsAlive, "The target is eliminated with the most votes.");
            Assert.AreEqual(5, game.Players.Count(x => x.IsAlive), "The disconnected player stays alive, so only the target is gone.");
        }

        [Test]
        public void Day_HostEndDay_ResolvesImmediately_AndRejectsOutsideDay()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, detective: false), Fixtures.Players(6), seed: 5);
            var p = game.Players;
            PlayerState target = p.First(x => x.Role.Id == "citizen" && x.Id != p[0].Id && x.Id != p[1].Id);

            Assert.IsTrue(game.SubmitVote(p[0].Id, target.Id, out string err), err);
            Assert.IsTrue(game.SubmitVote(p[1].Id, target.Id, out err), err);

            Assert.IsTrue(game.HostEndDay(out string error), error);
            Assert.AreEqual(GamePhase.Night, game.Phase);
            Assert.IsFalse(target.IsAlive);
            Assert.IsFalse(game.HostEndDay(out error));
            Assert.IsTrue(error.Contains("not running"), error);
        }

        // ------------------------------------------------------------------
        // Night phase
        // ------------------------------------------------------------------

        [Test]
        public void Night_MafiaKillAndDetectiveInvestigation_ResolveAtDawn()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, detective: true), Fixtures.Players(6), seed: 21);
            Fixtures.SkipDay(game);
            Assert.AreEqual(GamePhase.Night, game.Phase);

            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            PlayerState detective = Fixtures.ByRole(game, "detective");
            PlayerState victim = game.Players.First(p => p.Role.Id == "citizen");

            Assert.IsTrue(game.SubmitNightAction(mafia.Id, new[] { victim.Id }, out string err), err);
            Assert.AreEqual(GamePhase.Night, game.Phase, "Night must wait for the Detective.");
            Assert.IsTrue(mafia.HasActedThisNight);

            Assert.IsTrue(game.SubmitNightAction(detective.Id, new[] { mafia.Id }, out err), err);
            Assert.AreEqual(GamePhase.Day, game.Phase, "Night resolves when every acting role has chosen.");
            Assert.AreEqual(2, game.DayNumber);

            Assert.IsFalse(victim.IsAlive);
            Assert.AreEqual(5, game.Players.Count(p => p.IsAlive));
            Assert.IsTrue(game.Feed.Any(f => f.Text.Contains(victim.Name) && f.Text.Contains("found dead at dawn")));

            Assert.AreEqual(1, detective.PrivateNotes.Count);
            Assert.IsTrue(detective.PrivateNotes[0].Contains("Night 1"));
            Assert.IsTrue(detective.PrivateNotes[0].Contains(mafia.Name));
            Assert.IsTrue(detective.PrivateNotes[0].Contains("IS MAFIA"));
            Assert.AreEqual(0, mafia.PrivateNotes.Count);
            Assert.IsTrue(game.Players.Where(p => p.Id != detective.Id).All(p => p.PrivateNotes.Count == 0), "Only the Detective gets notes.");
            Assert.IsTrue(game.Players.All(p => !p.HasActedThisNight));
        }

        [Test]
        public void Night_DetectiveInvestigatingInnocent_GetsNotMafiaNote()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, detective: true), Fixtures.Players(6), seed: 21);
            Fixtures.SkipDay(game);

            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            PlayerState detective = Fixtures.ByRole(game, "detective");
            PlayerState citizen = game.Players.First(p => p.Role.Id == "citizen");

            Assert.IsTrue(game.SubmitNightAction(mafia.Id, new[] { citizen.Id }, out string err), err);
            Assert.IsTrue(game.SubmitNightAction(detective.Id, new[] { game.Players.Last(p => p.Id != mafia.Id && p.Id != detective.Id && p.Id != citizen.Id).Id }, out err), err);

            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.AreEqual(1, detective.PrivateNotes.Count);
            Assert.IsTrue(detective.PrivateNotes[0].Contains("is NOT Mafia"), detective.PrivateNotes[0]);
        }

        [Test]
        public void Night_MafiaTie_MeansNoKill()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 2, detective: false), Fixtures.Players(7), seed: 8);
            Fixtures.SkipDay(game);

            var mafia = game.Players.Where(p => p.Role.Id == "mafia").ToList();
            Assert.AreEqual(2, mafia.Count);
            var targets = game.Players.Where(p => p.Role.Id != "mafia").ToList();

            Assert.IsTrue(game.SubmitNightAction(mafia[0].Id, new[] { targets[0].Id }, out string err), err);
            Assert.AreEqual(GamePhase.Night, game.Phase);
            Assert.IsTrue(game.SubmitNightAction(mafia[1].Id, new[] { targets[1].Id }, out err), err);

            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.AreEqual(2, game.DayNumber);
            Assert.AreEqual(7, game.Players.Count(p => p.IsAlive), "A split Mafia vote kills nobody.");
            Assert.IsTrue(game.Feed.Any(f => f.Text.Contains("nobody was found dead")));
        }

        [Test]
        public void Night_MafiaPlurality_WithTwoMafia_KillsTarget()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 2, detective: false), Fixtures.Players(7), seed: 8);
            Fixtures.SkipDay(game);

            var mafia = game.Players.Where(p => p.Role.Id == "mafia").ToList();
            PlayerState victim = game.Players.First(p => p.Role.Id == "citizen");

            Assert.IsTrue(game.SubmitNightAction(mafia[0].Id, new[] { victim.Id }, out string err), err);
            Assert.IsTrue(game.SubmitNightAction(mafia[1].Id, new[] { victim.Id }, out err), err);

            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.IsFalse(victim.IsAlive);
            Assert.AreEqual(6, game.Players.Count(p => p.IsAlive));
        }

        [Test]
        public void Night_WaitsForEveryActingRole_ThereIsNoTimer()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, detective: true), Fixtures.Players(6), seed: 21);
            Fixtures.SkipDay(game);

            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            PlayerState detective = Fixtures.ByRole(game, "detective");
            PlayerState victim = game.Players.First(p => p.Role.Id == "citizen");

            // Only the Mafia has acted: the night must stay open until the Detective chooses too.
            Assert.IsTrue(game.SubmitNightAction(mafia.Id, new[] { victim.Id }, out string err), err);
            Assert.AreEqual(GamePhase.Night, game.Phase);
            Assert.IsTrue(victim.IsAlive, "Nobody dies until the night resolves.");

            Assert.IsTrue(game.SubmitNightAction(detective.Id, new[] { mafia.Id }, out err), err);
            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.AreEqual(2, game.DayNumber);
            Assert.IsFalse(victim.IsAlive);
        }

        [Test]
        public void Night_NonActorsNeverBlockResolution()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, detective: false), Fixtures.Players(6), seed: 21);
            Fixtures.SkipDay(game);

            // With no Detective there is exactly one acting role, so the Mafia's choice resolves the night.
            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            PlayerState victim = game.Players.First(p => p.Role.Id == "citizen");
            Assert.IsTrue(game.SubmitNightAction(mafia.Id, new[] { victim.Id }, out string err), err);

            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.AreEqual(2, game.DayNumber);
            Assert.IsFalse(victim.IsAlive);
        }

        [Test]
        public void Night_TargetRestrictions_AndPrompts_AreEnforced()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 2, detective: true), Fixtures.Players(8), seed: 21);
            Fixtures.SkipDay(game);

            var mafia = game.Players.Where(p => p.Role.Id == "mafia").ToList();
            PlayerState detective = Fixtures.ByRole(game, "detective");
            PlayerState citizen = game.Players.First(p => p.Role.Id == "citizen");

            // Self / teammate restrictions for Mafia.
            Assert.IsFalse(game.SubmitNightAction(mafia[0].Id, new[] { mafia[0].Id }, out string err));
            Assert.IsTrue(err.Contains("yourself"), err);
            Assert.IsFalse(game.SubmitNightAction(mafia[0].Id, new[] { mafia[1].Id }, out err));
            Assert.IsTrue(err.Contains("own team"), err);
            Assert.IsFalse(game.SubmitNightAction(mafia[0].Id, new string[0], out err));
            Assert.IsFalse(game.SubmitNightAction(mafia[0].Id, new[] { citizen.Id, detective.Id }, out err), "Kill takes exactly one target.");

            // Detective cannot target self; citizens have no night action.
            Assert.IsFalse(game.SubmitNightAction(detective.Id, new[] { detective.Id }, out err));
            Assert.IsTrue(err.Contains("yourself"), err);
            Assert.IsFalse(game.SubmitNightAction(citizen.Id, new[] { mafia[0].Id }, out err));
            Assert.IsTrue(err.Contains("no night action"), err);
            Assert.IsFalse(game.SubmitNightAction(mafia[0].Id, new[] { "ghost" }, out err));

            // Snapshots compute valid targets so the UI cannot send illegal choices.
            GameSnapshot mafiaSnap = game.BuildSnapshot(mafia[0].Id);
            Assert.IsNotNull(mafiaSnap.prompt);
            Assert.AreEqual("kill", mafiaSnap.prompt.kind);
            CollectionAssert.DoesNotContain(mafiaSnap.prompt.targetIds, mafia[0].Id);
            CollectionAssert.DoesNotContain(mafiaSnap.prompt.targetIds, mafia[1].Id);
            Assert.AreEqual(6, mafiaSnap.prompt.targetIds.Length, "8 players minus the 2 Mafia = 6 legal targets.");
            Assert.AreEqual(1, mafiaSnap.teammateIds.Length);
            Assert.AreEqual(mafia[1].Id, mafiaSnap.teammateIds[0]);

            GameSnapshot detectiveSnap = game.BuildSnapshot(detective.Id);
            Assert.IsNotNull(detectiveSnap.prompt);
            Assert.AreEqual("investigate", detectiveSnap.prompt.kind);
            CollectionAssert.DoesNotContain(detectiveSnap.prompt.targetIds, detective.Id);
            Assert.AreEqual(7, detectiveSnap.prompt.targetIds.Length);
            CollectionAssert.Contains(detectiveSnap.prompt.targetIds, mafia[0].Id);

            GameSnapshot citizenSnap = game.BuildSnapshot(citizen.Id);
            Assert.IsNull(citizenSnap.prompt, "Citizens have nothing to do at night.");
            Assert.AreEqual(0, citizenSnap.teammateIds.Length);
            Assert.IsFalse(citizenSnap.players.Any(p => p.isMafiaTeammate));

            // Each actor may only act once per night.
            Assert.IsTrue(game.SubmitNightAction(mafia[0].Id, new[] { citizen.Id }, out err), err);
            Assert.IsFalse(game.SubmitNightAction(mafia[0].Id, new[] { detective.Id }, out err));
            Assert.IsTrue(err.Contains("already acted"), err);
        }

        [Test]
        public void Night_DisconnectingLastNeededActor_ResolvesNight()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, detective: true), Fixtures.Players(6), seed: 21);
            Fixtures.SkipDay(game);

            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            PlayerState detective = Fixtures.ByRole(game, "detective");
            PlayerState victim = game.Players.First(p => p.Role.Id == "citizen");

            Assert.IsTrue(game.SubmitNightAction(mafia.Id, new[] { victim.Id }, out string err), err);
            Assert.AreEqual(GamePhase.Night, game.Phase);

            game.SetConnected(detective.Id, false);
            Assert.AreEqual(GamePhase.Day, game.Phase, "A disconnected Detective no longer blocks dawn.");
            Assert.IsFalse(victim.IsAlive);
            Assert.AreEqual(2, game.DayNumber);
            Assert.IsTrue(game.Feed.Any(f => f.Text.Contains(detective.Name) && f.Text.Contains("disconnected")));

            game.SetConnected(detective.Id, true);
            Assert.IsTrue(game.Feed.Any(f => f.Text.Contains(detective.Name) && f.Text.Contains("reconnected")));
        }

        // ------------------------------------------------------------------
        // Win conditions & snapshots
        // ------------------------------------------------------------------

        [Test]
        public void Win_TownWins_WhenLastMafiaIsVotedOut()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, detective: true), Fixtures.Players(6), seed: 21);
            PlayerState mafia = Fixtures.ByRole(game, "mafia");

            foreach (PlayerState voter in game.Players.Where(p => p.Id != mafia.Id).ToList())
            {
                if (game.Phase != GamePhase.Day) break;
                Assert.IsTrue(game.SubmitVote(voter.Id, mafia.Id, out string voteError), voteError);
            }
            // The day only closes once every living player has voted — the Mafia skips.
            Assert.AreEqual(GamePhase.Day, game.Phase, "The day waits for the Mafia's vote too.");
            Assert.IsTrue(game.SubmitVote(mafia.Id, GameConstants.SkipVote, out string mafiaVoteError), mafiaVoteError);

            Assert.AreEqual(GamePhase.GameOver, game.Phase);
            Assert.AreEqual("town", game.WinnerTeam);
            Assert.IsFalse(mafia.IsAlive);

            GameSnapshot mafiaSnap = game.BuildSnapshot(mafia.Id);
            Assert.AreEqual("gameover", mafiaSnap.phase);
            Assert.IsNotNull(mafiaSnap.gameOver);
            Assert.AreEqual("town", mafiaSnap.gameOver.winner);
            Assert.AreEqual("TOWN WINS", mafiaSnap.gameOver.title);
            Assert.AreEqual(6, mafiaSnap.gameOver.reveals.Length);
            Assert.IsTrue(mafiaSnap.gameOver.reveals.All(r => !string.IsNullOrEmpty(r.roleName)));
            Assert.AreEqual(1, mafiaSnap.gameOver.reveals.Count(r => r.team == "Mafia"));
            Assert.IsFalse(mafiaSnap.youAlive);
            Assert.IsTrue(game.Feed.Any(f => f.Tone == "win"));
            Assert.IsFalse(game.SubmitVote(mafia.Id, "p2", out string err));
            Assert.IsFalse(game.SubmitNightAction(mafia.Id, new[] { "p2" }, out err));

            // A rematch resets everything.
            game.ResetToLobby();
            Assert.AreEqual(GamePhase.Lobby, game.Phase);
            Assert.AreEqual(0, game.Players.Count);
            game.StartGame(Fixtures.Settings(mafia: 1, detective: true), Fixtures.Players(6), seed: 99);
            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.AreEqual(1, game.DayNumber);
            Assert.IsTrue(game.Players.All(p => p.IsAlive));
        }

        [Test]
        public void Win_MafiaWins_WhenMafiaReachParity()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, detective: false), Fixtures.Players(4), seed: 21);

            // Day 1: skip. Night 1: kill a town player.
            Fixtures.SkipDay(game);
            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            PlayerState victim1 = game.Players.First(p => p.Id != mafia.Id);
            Assert.IsTrue(game.SubmitNightAction(mafia.Id, new[] { victim1.Id }, out string err), err);
            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.AreEqual(2, game.DayNumber);
            Assert.AreEqual(3, game.Players.Count(p => p.IsAlive));

            // Day 2: skip. Night 2: kill again -> 1 Mafia vs 1 Town = Mafia wins.
            Fixtures.SkipDay(game);
            PlayerState victim2 = game.Players.First(p => p.IsAlive && p.Id != mafia.Id);
            Assert.IsTrue(game.SubmitNightAction(mafia.Id, new[] { victim2.Id }, out err), err);

            Assert.AreEqual(GamePhase.GameOver, game.Phase);
            Assert.AreEqual("mafia", game.WinnerTeam);
            GameSnapshot snap = game.BuildSnapshot(mafia.Id);
            Assert.AreEqual("MAFIA WINS", snap.gameOver.title);
            Assert.AreEqual("mafia", snap.gameOver.winner);
            Assert.AreEqual(4, snap.gameOver.reveals.Length);
        }

        [Test]
        public void Snapshots_DoNotLeakRolesOrVotes_ToOtherPlayers()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, detective: true), Fixtures.Players(6), seed: 21);

            foreach (PlayerState viewer in game.Players)
            {
                GameSnapshot snap = game.BuildSnapshot(viewer.Id);
                Assert.AreEqual("day", snap.phase);
                Assert.AreEqual(viewer.Id, snap.youId);
                Assert.AreEqual(viewer.Role.Id, snap.youRoleId);
                Assert.AreEqual(viewer.Role.DisplayName, snap.youRoleName);
                Assert.IsNotNull(snap.players);
                Assert.AreEqual(6, snap.players.Length);
                Assert.IsTrue(snap.players.All(p => string.IsNullOrEmpty(p.roleId) && string.IsNullOrEmpty(p.roleName)),
                    "Roles must not leak during play, even when RevealEliminatedRoles is on for the feed.");
                Assert.IsTrue(snap.players.All(p => !p.isMafia), "Mafia flags are only populated at game over.");
                int youCount = snap.players.Count(p => p.isYou);
                Assert.AreEqual(1, youCount);
                Assert.AreEqual(viewer.Id == game.Players[0].Id, snap.canEndDay);
            }
        }

        [Test]
        public void Snapshots_ShowLiveVoteTallies_AndMafiaTeamInfo()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 2, detective: false), Fixtures.Players(7), seed: 33);
            var mafia = game.Players.Where(p => p.Role.Id == "mafia").ToList();
            var town = game.Players.Where(p => p.Role.Id != "mafia").ToList();

            Assert.IsTrue(game.SubmitVote(town[0].Id, town[1].Id, out string err), err);
            Assert.IsTrue(game.SubmitVote(town[2].Id, town[1].Id, out err), err);
            Assert.IsTrue(game.SubmitVote(mafia[0].Id, town[3].Id, out err), err);

            GameSnapshot mafiaSnap = game.BuildSnapshot(mafia[0].Id);
            Assert.AreEqual("Mafia", mafiaSnap.youTeam);
            Assert.AreEqual(1, mafiaSnap.dayNumber);
            GamePlayerView target = mafiaSnap.players.First(p => p.id == town[1].Id);
            Assert.AreEqual(2, target.votesReceived);
            Assert.AreEqual(town[3].Id, mafiaSnap.players.First(p => p.id == mafia[0].Id).voteChoice);
            Assert.AreEqual(1, mafiaSnap.teammateIds.Length);
            Assert.AreEqual(mafia[1].Id, mafiaSnap.teammateIds[0]);
            Assert.AreEqual(1, mafiaSnap.players.Count(p => p.isMafiaTeammate));
            Assert.IsTrue(mafiaSnap.players.First(p => p.id == mafia[1].Id).isMafiaTeammate);

            GameSnapshot townSnap = game.BuildSnapshot(town[3].Id);
            Assert.AreEqual("Town", townSnap.youTeam);
            Assert.AreEqual(0, townSnap.teammateIds.Length);
            Assert.IsFalse(townSnap.players.Any(p => p.isMafiaTeammate));
        }

        // ------------------------------------------------------------------
        // Settings and names
        // ------------------------------------------------------------------

        [Test]
        public void Settings_ClampAndValidate()
        {
            var settings = new GameSettings { MafiaCount = 99 };
            settings.Clamp();
            Assert.AreEqual(99, settings.MafiaCount, "Player-count clamping happens in ValidateFor/ClampMafiaCount.");
            Assert.AreEqual(1, GameSettings.ClampMafiaCount(99, 4));
            Assert.AreEqual(2, GameSettings.ClampMafiaCount(99, 6));
            Assert.AreEqual(1, GameSettings.MaxMafiaFor(3));

            Assert.IsNull(Fixtures.Settings(mafia: 1).ValidateFor(4));
            Assert.IsNotNull(Fixtures.Settings(mafia: 0).ValidateFor(6));
            Assert.IsNotNull(Fixtures.Settings(mafia: 1).ValidateFor(3));
            Assert.IsNotNull(Fixtures.Settings(mafia: 2).ValidateFor(4));
            Assert.IsNotNull(Fixtures.Settings(mafia: 3).ValidateFor(6));
            Assert.IsNotNull(Fixtures.Settings(mafia: 1).ValidateFor(17));
        }

        [Test]
        public void NameRules_CleanAndValidate()
        {
            Assert.IsTrue(NameRules.IsValid("  Vuk  ", out string cleaned, out string error), error);
            Assert.AreEqual("Vuk", cleaned);

            Assert.IsTrue(NameRules.IsValid("Player 1234", out cleaned, out error));
            Assert.AreEqual("Player 1234", cleaned);

            Assert.IsFalse(NameRules.IsValid("A", out cleaned, out error));
            Assert.IsNotNull(error);
            Assert.IsFalse(NameRules.IsValid("ThisNameIsWayTooLongForTheGame", out cleaned, out error));
            Assert.IsFalse(NameRules.IsValid("bad<script>", out cleaned, out error));
            Assert.IsFalse(NameRules.IsValid("   ", out cleaned, out error));

            string longRaw = new string('a', 40);
            Assert.AreEqual(NameRules.MaxLength, NameRules.Clean(longRaw).Length);
            Assert.IsTrue(NameRules.RandomName(new Random(1)).StartsWith("Player"));
            Assert.IsNotNull(NameRules.Clean("Mr\tSmith"));
        }

        [Test]
        public void GameSettings_FormatSummary_IncludesAllValues()
        {
            string summary = new GameSettings { MafiaCount = 2, IncludeDetective = false, RevealEliminatedRoles = true }.FormatSummary();
            StringAssert.Contains("2 Mafia", summary);
            StringAssert.Contains("Detective OFF", summary);
            StringAssert.Contains("revealed", summary);
            StringAssert.DoesNotContain("Day", summary);
            StringAssert.DoesNotContain("Night", summary);
        }
    }
}
