using System.Linq;
using Mafia.Core;
using NUnit.Framework;
using UnityEngine;

namespace Mafia.Tests
{
    /// <summary>Covers the live bad-team board, tentative drafts and the citizen night check-in.&lt;/summary&gt;
    public class TeamBoardAndNotebookTests
    {
        // ------------------------------------------------------------------
        // Live team board
        // ------------------------------------------------------------------

        [Test]
        public void TeamBoard_IsShownOnlyToBadTeamAtNight()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, lady: true), Fixtures.Players(5), seed: 41);
            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            PlayerState lady = Fixtures.ByRole(game, "lady");
            var citizens = game.Players.Where(p => p.Role.Id == "citizen").ToList();

            foreach (PlayerState p in game.Players)
            {
                Assert.IsNull(game.BuildSnapshot(p.Id).teamBoard, "No team board during the day.");
            }

            Fixtures.SkipDay(game);
            Assert.AreEqual(GamePhase.Night, game.Phase);

            GameSnapshot mafiaSnap = game.BuildSnapshot(mafia.Id);
            Assert.IsNotNull(mafiaSnap.teamBoard, "The Mafia sees the board at night.");
            Assert.AreEqual(2, mafiaSnap.teamBoard.rows.Length);

            TeamBoardRowView mafiaRow = mafiaSnap.teamBoard.rows.Single(r => r.playerId == mafia.Id);
            Assert.AreEqual(mafia.Name, mafiaRow.name);
            Assert.AreEqual("Mafia", mafiaRow.roleName);
            Assert.AreEqual("kill", mafiaRow.actionKind);
            Assert.IsFalse(mafiaRow.lockedIn);
            Assert.AreEqual(0, mafiaRow.targetIds.Length);

            TeamBoardRowView ladyRow = mafiaSnap.teamBoard.rows.Single(r => r.playerId == lady.Id);
            Assert.AreEqual(lady.Name, ladyRow.name);
            Assert.AreEqual("Lady", ladyRow.roleName);
            Assert.AreEqual("silence", ladyRow.actionKind);
            Assert.IsFalse(ladyRow.lockedIn);

            GameSnapshot ladySnap = game.BuildSnapshot(lady.Id);
            Assert.IsNotNull(ladySnap.teamBoard, "The Lady sees the board at night.");
            Assert.AreEqual(2, ladySnap.teamBoard.rows.Length);

            foreach (PlayerState citizen in citizens)
            {
                Assert.IsNull(game.BuildSnapshot(citizen.Id).teamBoard, "Citizens never see the team board.");
            }
        }

        [Test]
        public void TeamBoard_IsHiddenWhenOnlyOneBadTeamMemberIsActive()
        {
            // A lone Mafia has nobody to coordinate with.
            var lone = new MafiaGame();
            lone.StartGame(Fixtures.Settings(mafia: 1), Fixtures.Players(4), seed: 42);
            Fixtures.SkipDay(lone);
            PlayerState soloMafia = Fixtures.ByRole(lone, "mafia");
            Assert.IsNull(lone.BuildSnapshot(soloMafia.Id).teamBoard);

            // Two Mafia members do get the board.
            var pair = new MafiaGame();
            pair.StartGame(Fixtures.Settings(mafia: 2), Fixtures.Players(6), seed: 43);
            Fixtures.SkipDay(pair);
            foreach (PlayerState mafia in pair.Players.Where(p => p.Role.Team == Team.Mafia))
            {
                GameSnapshot snap = pair.BuildSnapshot(mafia.Id);
                Assert.IsNotNull(snap.teamBoard);
                Assert.AreEqual(2, snap.teamBoard.rows.Length);
            }
        }

        [Test]
        public void TeamBoard_ShowsTentativePicksLive_ThenLockedPicks()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, lady: true), Fixtures.Players(5), seed: 44);
            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            PlayerState lady = Fixtures.ByRole(game, "lady");
            var citizens = game.Players.Where(p => p.Role.Id == "citizen").ToList();
            PlayerState first = citizens[0];
            PlayerState second = citizens[1];
            PlayerState third = citizens[2];

            // Drafts are a night-only idea.
            Assert.IsFalse(game.SubmitNightDraft(mafia.Id, new[] { first.Id }, out string error));
            StringAssert.Contains("during the night", error);

            Fixtures.SkipDay(game);
            Assert.AreEqual(GamePhase.Night, game.Phase);

            // Only the bad team shares picks.
            Assert.IsFalse(game.SubmitNightDraft(first.Id, new[] { mafia.Id }, out error));
            StringAssert.Contains("Mafia team", error);

            // Mafia tentatively picks a victim: the Lady sees it, nothing is committed.
            Assert.IsTrue(game.SubmitNightDraft(mafia.Id, new[] { first.Id }, out error), error);
            Assert.AreEqual(GamePhase.Night, game.Phase);
            Assert.IsFalse(game.BuildSnapshot(mafia.Id).prompt.alreadyActed, "A draft is not a locked-in action.");

            GameSnapshot mafiaSnap = game.BuildSnapshot(mafia.Id);
            TeamBoardRowView ownRow = mafiaSnap.teamBoard.rows.Single(r => r.playerId == mafia.Id);
            Assert.IsFalse(ownRow.lockedIn);
            CollectionAssert.AreEqual(new[] { first.Id }, ownRow.targetIds);

            GameSnapshot ladySnap = game.BuildSnapshot(lady.Id);
            TeamBoardRowView seenByLady = ladySnap.teamBoard.rows.Single(r => r.playerId == mafia.Id);
            Assert.IsFalse(seenByLady.lockedIn);
            CollectionAssert.AreEqual(new[] { first.Id }, seenByLady.targetIds);
            Assert.IsNull(game.BuildSnapshot(first.Id).teamBoard, "Citizens never see drafts.");

            // Mafia changes their mind; the board follows the latest draft.
            Assert.IsTrue(game.SubmitNightDraft(mafia.Id, new[] { second.Id }, out error), error);
            CollectionAssert.AreEqual(new[] { second.Id },
                game.BuildSnapshot(lady.Id).teamBoard.rows.Single(r => r.playerId == mafia.Id).targetIds);

            // Illegal drafts are rejected and leave the previous pick untouched.
            Assert.IsFalse(game.SubmitNightDraft(mafia.Id, new[] { lady.Id }, out error));
            StringAssert.Contains("own team", error);
            Assert.IsFalse(game.SubmitNightDraft(mafia.Id, new[] { mafia.Id }, out error));
            CollectionAssert.AreEqual(new[] { second.Id },
                game.BuildSnapshot(lady.Id).teamBoard.rows.Single(r => r.playerId == mafia.Id).targetIds);

            // The Lady shares her silence pick too, and the Mafia sees it.
            Assert.IsTrue(game.SubmitNightDraft(lady.Id, new[] { third.Id }, out error), error);
            CollectionAssert.AreEqual(new[] { third.Id },
                game.BuildSnapshot(mafia.Id).teamBoard.rows.Single(r => r.playerId == lady.Id).targetIds);

            // An empty draft clears the row.
            Assert.IsTrue(game.SubmitNightDraft(mafia.Id, new string[0], out error), error);
            Assert.AreEqual(0, game.BuildSnapshot(lady.Id).teamBoard.rows.Single(r => r.playerId == mafia.Id).targetIds.Length);
            Assert.IsTrue(game.SubmitNightDraft(mafia.Id, new[] { second.Id }, out error), error);

            // Locking in commits the action, marks the row locked and drops the draft.
            Assert.IsTrue(game.SubmitNightAction(mafia.Id, new[] { second.Id }, out error), error);
            Assert.AreEqual(GamePhase.Night, game.Phase, "The night still waits for the Lady.");
            GameSnapshot afterLock = game.BuildSnapshot(lady.Id);
            TeamBoardRowView lockedRow = afterLock.teamBoard.rows.Single(r => r.playerId == mafia.Id);
            Assert.IsTrue(lockedRow.lockedIn);
            CollectionAssert.AreEqual(new[] { second.Id }, lockedRow.targetIds);
            TeamBoardRowView ladyDraft = afterLock.teamBoard.rows.Single(r => r.playerId == lady.Id);
            Assert.IsFalse(ladyDraft.lockedIn);
            CollectionAssert.AreEqual(new[] { third.Id }, ladyDraft.targetIds, "A teammate's untouched draft stays visible.");

            // A locked player cannot change or clear their pick through the board.
            Assert.IsFalse(game.SubmitNightDraft(mafia.Id, new[] { first.Id }, out error));
            StringAssert.Contains("locked in", error);
            Assert.IsFalse(game.SubmitNightDraft(mafia.Id, new string[0], out error));

            // Once the Lady locks in, the night resolves and the board disappears at dawn.
            Assert.IsTrue(game.SubmitNightAction(lady.Id, new[] { third.Id }, out error), error);
            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.IsFalse(second.IsAlive);
            Assert.IsNull(game.BuildSnapshot(lady.Id).teamBoard, "The board only exists at night.");
            Assert.IsNull(game.BuildSnapshot(mafia.Id).teamBoard);
        }

        [Test]
        public void TeamBoard_DropsDraftsOnDisconnect_AndHidesDisconnectedTeammates()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, lady: true), Fixtures.Players(5), seed: 45);
            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            PlayerState lady = Fixtures.ByRole(game, "lady");
            PlayerState victim = game.Players.First(p => p.Role.Id == "citizen");
            Fixtures.SkipDay(game);

            Assert.IsTrue(game.SubmitNightDraft(lady.Id, new[] { victim.Id }, out string error), error);
            Assert.IsTrue(game.SubmitNightDraft(mafia.Id, new[] { victim.Id }, out error), error);

            game.SetConnected(lady.Id, false);
            Assert.IsNull(game.BuildSnapshot(mafia.Id).teamBoard, "One active bad-team member has nobody to coordinate with.");

            game.SetConnected(lady.Id, true);
            GameSnapshot boardAfter = game.BuildSnapshot(mafia.Id);
            Assert.IsNotNull(boardAfter.teamBoard);
            Assert.AreEqual(2, boardAfter.teamBoard.rows.Length);
            Assert.AreEqual(0, boardAfter.teamBoard.rows.Single(r => r.playerId == lady.Id).targetIds.Length,
                "A disconnected player's draft is dropped.");
            CollectionAssert.AreEqual(new[] { victim.Id },
                boardAfter.teamBoard.rows.Single(r => r.playerId == mafia.Id).targetIds,
                "The remaining Mafia's own draft survives.");
        }

        // ------------------------------------------------------------------
        // Bad-team teammate labels
        // ------------------------------------------------------------------

        [Test]
        public void BadTeamViews_SeeEachOthersRealRole()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, lady: true), Fixtures.Players(5), seed: 50);
            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            PlayerState lady = Fixtures.ByRole(game, "lady");
            PlayerState citizen = game.Players.First(p => p.Role.Id == "citizen");

            GameSnapshot mafiaSnap = game.BuildSnapshot(mafia.Id);
            GamePlayerView ladyView = mafiaSnap.players.Single(p => p.id == lady.Id);
            Assert.IsTrue(ladyView.isMafiaTeammate);
            Assert.AreEqual("lady", ladyView.roleId);
            Assert.AreEqual("Lady", ladyView.roleName, "The Mafia sees the Lady as Lady, not as Mafia.");
            Assert.AreEqual(RoleCatalog.Lady.ColorHex, ladyView.roleColorHex);

            GameSnapshot ladySnap = game.BuildSnapshot(lady.Id);
            GamePlayerView mafiaView = ladySnap.players.Single(p => p.id == mafia.Id);
            Assert.IsTrue(mafiaView.isMafiaTeammate);
            Assert.AreEqual("mafia", mafiaView.roleId);
            Assert.AreEqual("Mafia", mafiaView.roleName);

            // A player's own row and the town's view stay free of role data.
            GamePlayerView ownRow = mafiaSnap.players.Single(p => p.id == mafia.Id);
            Assert.IsFalse(ownRow.isMafiaTeammate);
            Assert.IsTrue(string.IsNullOrEmpty(ownRow.roleName));
            foreach (GamePlayerView p in game.BuildSnapshot(citizen.Id).players)
            {
                Assert.IsFalse(p.isMafiaTeammate);
                Assert.IsTrue(string.IsNullOrEmpty(p.roleName), "Town players learn nothing about roles during the game.");
                Assert.AreEqual(string.Empty, p.roleId ?? string.Empty);
            }
        }

        // ------------------------------------------------------------------
        // Citizen night check-in (trust / distrust)
        // ------------------------------------------------------------------

        [Test]
        public void NightNote_CitizensTrustAndDistrustBecomePrivateNotesAtDawn()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1), Fixtures.Players(5), seed: 51);
            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            var citizens = game.Players.Where(p => p.Role.Id == "citizen").ToList();
            PlayerState thinker = citizens[0];
            PlayerState trusted = citizens[1];
            PlayerState distrusted = citizens[2];

            Assert.IsFalse(game.SubmitNightNote(thinker.Id, trusted.Id, distrusted.Id, out string error));
            StringAssert.Contains("during the night", error);

            Fixtures.SkipDay(game);
            Assert.AreEqual(GamePhase.Night, game.Phase);

            // A check-in is private, optional and never resolves the night.
            Assert.IsTrue(game.SubmitNightNote(thinker.Id, trusted.Id, distrusted.Id, out error), error);
            Assert.AreEqual(GamePhase.Night, game.Phase);
            GameSnapshot thinkerSnap = game.BuildSnapshot(thinker.Id);
            Assert.AreEqual(trusted.Id, thinkerSnap.youTrustId);
            Assert.AreEqual(distrusted.Id, thinkerSnap.youDistrustId);
            Assert.AreEqual(0, thinkerSnap.notes.Length, "Notes arrive at dawn, not before.");
            Assert.IsNull(game.BuildSnapshot(trusted.Id).youTrustId);
            Assert.IsNull(game.BuildSnapshot(trusted.Id).youDistrustId);

            // Changing the answers replaces the earlier picks; only one set is written per night.
            Assert.IsTrue(game.SubmitNightNote(thinker.Id, distrusted.Id, trusted.Id, out error), error);
            GameSnapshot changed = game.BuildSnapshot(thinker.Id);
            Assert.AreEqual(distrusted.Id, changed.youTrustId);
            Assert.AreEqual(trusted.Id, changed.youDistrustId);

            // One-sided answers are fine and the other side stays unset.
            Assert.IsTrue(game.SubmitNightNote(thinker.Id, trusted.Id, string.Empty, out error), error);
            Assert.AreEqual(trusted.Id, game.BuildSnapshot(thinker.Id).youTrustId);
            Assert.IsNull(game.BuildSnapshot(thinker.Id).youDistrustId);

            // Restore both answers; then the Mafia's kill ends the night.
            Assert.IsTrue(game.SubmitNightNote(thinker.Id, trusted.Id, distrusted.Id, out error), error);
            Assert.IsTrue(game.SubmitNightAction(mafia.Id, new[] { trusted.Id }, out error), error);
            Assert.AreEqual(GamePhase.Day, game.Phase);

            GameSnapshot dawn = game.BuildSnapshot(thinker.Id);
            Assert.IsNull(dawn.youTrustId, "Answers are cleared at dawn.");
            Assert.IsNull(dawn.youDistrustId);
            Assert.AreEqual(2, dawn.notes.Length);
            Assert.AreEqual("Night 1: You trusted " + trusted.Name + ".", dawn.notes[0]);
            Assert.AreEqual("Night 1: You did not trust " + distrusted.Name + ".", dawn.notes[1]);
            Assert.AreEqual(0, game.BuildSnapshot(mafia.Id).notes.Length);
            Assert.AreEqual(0, game.BuildSnapshot(distrusted.Id).notes.Length);
            Assert.IsFalse(game.Feed.Any(f => f.Text.Contains("trust")), "Check-in answers never reach the town feed.");
        }

        [Test]
        public void NightNote_OnlyCitizensAnswer_AndTargetsAreValidated()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, doctor: true), Fixtures.Players(5), seed: 52);
            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            PlayerState doctor = Fixtures.ByRole(game, "doctor");
            var citizens = game.Players.Where(p => p.Role.Id == "citizen").ToList();
            PlayerState a = citizens[0];
            PlayerState b = citizens[1];
            PlayerState c = citizens[2];

            Fixtures.SkipDay(game);

            // Night roles never get the check-in question.
            Assert.IsFalse(game.SubmitNightNote(mafia.Id, a.Id, b.Id, out string error));
            StringAssert.Contains("Citizens", error);
            Assert.IsFalse(game.SubmitNightNote(doctor.Id, a.Id, b.Id, out error));
            StringAssert.Contains("Citizens", error);
            Assert.IsNull(game.BuildSnapshot(mafia.Id).youTrustId);

            // Self, unknown and identical picks are rejected.
            Assert.IsFalse(game.SubmitNightNote(a.Id, a.Id, string.Empty, out error));
            StringAssert.Contains("yourself", error);
            Assert.IsFalse(game.SubmitNightNote(a.Id, string.Empty, a.Id, out error));
            StringAssert.Contains("yourself", error);
            Assert.IsFalse(game.SubmitNightNote(a.Id, "ghost", string.Empty, out error));
            StringAssert.Contains("does not exist", error);
            Assert.IsFalse(game.SubmitNightNote(a.Id, b.Id, b.Id, out error));
            StringAssert.Contains("different players", error);
            Assert.IsNull(game.BuildSnapshot(a.Id).youTrustId);
            Assert.IsNull(game.BuildSnapshot(a.Id).youDistrustId);

            // Clearing goes back to unanswered.
            Assert.IsTrue(game.SubmitNightNote(a.Id, b.Id, string.Empty, out error), error);
            Assert.AreEqual(b.Id, game.BuildSnapshot(a.Id).youTrustId);
            Assert.IsTrue(game.SubmitNightNote(a.Id, string.Empty, string.Empty, out error), error);
            Assert.IsNull(game.BuildSnapshot(a.Id).youTrustId);

            // Night 1: the Doctor saves c, b dies; a's saved answer still becomes a note.
            Assert.IsTrue(game.SubmitNightNote(a.Id, b.Id, c.Id, out error), error);
            Assert.IsTrue(game.SubmitNightAction(mafia.Id, new[] { b.Id }, out error), error);
            Assert.IsTrue(game.SubmitNightAction(doctor.Id, new[] { c.Id }, out error), error);
            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.IsFalse(b.IsAlive);
            Assert.IsTrue(c.IsAlive);
            Assert.AreEqual(2, game.BuildSnapshot(a.Id).notes.Length);

            // Daytime does not accept notes.
            Assert.IsFalse(game.SubmitNightNote(a.Id, c.Id, string.Empty, out error));
            StringAssert.Contains("during the night", error);

            Fixtures.SkipDay(game);
            Assert.AreEqual(GamePhase.Night, game.Phase);

            // The dead cannot write notes, and dead targets are rejected.
            Assert.IsFalse(game.SubmitNightNote(b.Id, a.Id, c.Id, out error));
            StringAssert.Contains("dead", error);
            Assert.IsFalse(game.SubmitNightNote(a.Id, b.Id, string.Empty, out error));
            StringAssert.Contains("out of the game", error);
            Assert.IsFalse(game.SubmitNightNote(a.Id, string.Empty, b.Id, out error));
            StringAssert.Contains("out of the game", error);

            // A disconnected citizen cannot write notes either.
            game.SetConnected(a.Id, false);
            Assert.IsFalse(game.SubmitNightNote(a.Id, c.Id, string.Empty, out error));
            StringAssert.Contains("disconnected", error);
        }

        [Test]
        public void NightNote_UnansweredCitizensGetNoNotes()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1), Fixtures.Players(4), seed: 55);
            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            PlayerState citizen = game.Players.First(p => p.Role.Id == "citizen");
            PlayerState victim = game.Players.Where(p => p.Role.Id == "citizen").Skip(1).First();

            Fixtures.SkipDay(game);
            Assert.IsTrue(game.SubmitNightAction(mafia.Id, new[] { victim.Id }, out string error), error);
            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.AreEqual(0, game.BuildSnapshot(citizen.Id).notes.Length);
            Assert.IsNull(game.BuildSnapshot(citizen.Id).youTrustId);
        }

        [Test]
        public void NightNote_AuthorKilledThatNight_StillKeepsTheirNote()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1), Fixtures.Players(4), seed: 56);
            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            var citizens = game.Players.Where(p => p.Role.Id == "citizen").ToList();
            PlayerState author = citizens[0];
            PlayerState other = citizens[1];

            Fixtures.SkipDay(game);
            Assert.IsTrue(game.SubmitNightNote(author.Id, other.Id, string.Empty, out string error), error);
            Assert.IsTrue(game.SubmitNightAction(mafia.Id, new[] { author.Id }, out error), error);
            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.IsFalse(author.IsAlive);

            GameSnapshot dead = game.BuildSnapshot(author.Id);
            Assert.AreEqual(1, dead.notes.Length, "A note written before dying is still recorded at dawn.");
            Assert.AreEqual("Night 1: You trusted " + other.Name + ".", dead.notes[0]);
            Assert.IsNull(dead.youTrustId);
        }

        // ------------------------------------------------------------------
        // Notebook: anyone can add trust / distrust notes at any time
        // ------------------------------------------------------------------

        [Test]
        public void NotebookNote_AnyRoleCanAddTrustOrDistrustNotesDuringDayAndNight()
        {
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, doctor: true), Fixtures.Players(5), seed: 57);
            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            PlayerState doctor = Fixtures.ByRole(game, "doctor");
            var citizens = game.Players.Where(p => p.Role.Id == "citizen").ToList();
            PlayerState alice = citizens[0];
            PlayerState bob = citizens[1];
            PlayerState cara = citizens[2];

            // Day: the Mafia, the Doctor and a Citizen can each add a note right away.
            Assert.IsTrue(game.AddNotebookNote(mafia.Id, true, alice.Id, out string error), error);
            Assert.IsTrue(game.AddNotebookNote(doctor.Id, false, mafia.Id, out error), error);
            Assert.IsTrue(game.AddNotebookNote(alice.Id, true, mafia.Id, out error), error);

            GameSnapshot mafiaDay = game.BuildSnapshot(mafia.Id);
            Assert.AreEqual(GamePhase.Day, game.Phase, "A note must never end the day.");
            Assert.AreEqual(1, mafiaDay.notes.Length);
            Assert.AreEqual("Day 1: You trusted " + alice.Name + ".", mafiaDay.notes[0]);
            Assert.IsNull(mafiaDay.youTrustId, "Manual notes are separate from the night check-in.");
            Assert.AreEqual("Day 1: You did not trust " + mafia.Name + ".", game.BuildSnapshot(doctor.Id).notes.Single());
            Assert.AreEqual("Day 1: You trusted " + mafia.Name + ".", game.BuildSnapshot(alice.Id).notes.Single());
            Assert.AreEqual(0, game.BuildSnapshot(bob.Id).notes.Length, "Notes are private to their author.");
            Assert.AreEqual(0, game.BuildSnapshot(cara.Id).notes.Length);
            Assert.IsFalse(game.Feed.Any(f => f.Text.Contains("trust")), "Notes never reach the town feed.");

            // Night: notes can still be added, by any role, without resolving the night.
            Fixtures.SkipDay(game);
            Assert.AreEqual(GamePhase.Night, game.Phase);

            Assert.IsTrue(game.AddNotebookNote(mafia.Id, false, bob.Id, out error), error);
            Assert.IsTrue(game.AddNotebookNote(alice.Id, true, cara.Id, out error), error);
            Assert.AreEqual(GamePhase.Night, game.Phase, "A note must never end the night.");
            Assert.AreEqual(2, game.BuildSnapshot(mafia.Id).notes.Length);
            Assert.AreEqual("Night 1: You did not trust " + bob.Name + ".", game.BuildSnapshot(mafia.Id).notes[1]);
            Assert.AreEqual("Night 1: You trusted " + cara.Name + ".", game.BuildSnapshot(alice.Id).notes[1]);

            // Notes survive the night, even for an author who dies.
            Assert.IsTrue(game.SubmitNightAction(mafia.Id, new[] { alice.Id }, out error), error);
            Assert.IsTrue(game.SubmitNightAction(doctor.Id, new[] { bob.Id }, out error), error);
            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.IsFalse(alice.IsAlive);

            GameSnapshot deadAlice = game.BuildSnapshot(alice.Id);
            Assert.AreEqual(2, deadAlice.notes.Length, "The notes written before dying are kept.");
            Assert.AreEqual("Night 1: You trusted " + cara.Name + ".", deadAlice.notes[1]);
        }

        [Test]
        public void NotebookNote_RejectsInvalidWritersAndTargets()
        {
            var game = new MafiaGame();
            Assert.IsFalse(game.AddNotebookNote("p1", true, "p2", out string error));
            StringAssert.Contains("during a game", error);

            game.StartGame(Fixtures.Settings(mafia: 1), Fixtures.Players(4), seed: 58);
            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            var citizens = game.Players.Where(p => p.Role.Id == "citizen").ToList();
            PlayerState a = citizens[0];
            PlayerState b = citizens[1];
            PlayerState c = citizens[2];

            Assert.IsFalse(game.AddNotebookNote("ghost", true, a.Id, out error));
            StringAssert.Contains("not part of this game", error);
            Assert.IsFalse(game.AddNotebookNote(a.Id, true, a.Id, out error));
            StringAssert.Contains("yourself", error);
            Assert.IsFalse(game.AddNotebookNote(a.Id, true, "ghost", out error));
            StringAssert.Contains("does not exist", error);
            Assert.AreEqual(0, game.BuildSnapshot(a.Id).notes.Length, "A rejected note writes nothing.");

            // A disconnected player cannot write notes.
            game.SetConnected(b.Id, false);
            Assert.IsFalse(game.AddNotebookNote(b.Id, true, a.Id, out error));
            StringAssert.Contains("disconnected", error);
            game.SetConnected(b.Id, true);

            // Night 1: c dies. The dead cannot write notes or be picked.
            Fixtures.SkipDay(game);
            Assert.IsTrue(game.SubmitNightAction(mafia.Id, new[] { c.Id }, out error), error);
            Assert.AreEqual(GamePhase.Day, game.Phase);
            Assert.IsFalse(c.IsAlive);

            Assert.IsFalse(game.AddNotebookNote(c.Id, true, a.Id, out error));
            StringAssert.Contains("dead", error);
            Assert.IsFalse(game.AddNotebookNote(a.Id, true, c.Id, out error));
            StringAssert.Contains("out of the game", error);
            Assert.AreEqual(0, game.BuildSnapshot(c.Id).notes.Length);
            Assert.AreEqual(0, game.BuildSnapshot(a.Id).notes.Length);

            // Night 2: a dies and the Mafia wins. No notes after game over.
            Fixtures.SkipDay(game);
            Assert.IsTrue(game.SubmitNightAction(mafia.Id, new[] { a.Id }, out error), error);
            Assert.AreEqual(GamePhase.GameOver, game.Phase);
            Assert.IsFalse(game.AddNotebookNote(mafia.Id, true, b.Id, out error));
            StringAssert.Contains("during a game", error);
        }

        // ------------------------------------------------------------------
        // Wire format
        // ------------------------------------------------------------------

        [Test]
        public void NewSnapshotFields_RoundTripThroughJson()
        {
            var snap = new GameSnapshot
            {
                phase = "night",
                youTrustId = "p3",
                youDistrustId = "p4",
                teamBoard = new TeamBoardView
                {
                    rows = new[]
                    {
                        new TeamBoardRowView
                        {
                            playerId = "p1",
                            name = "Ann",
                            roleName = "Mafia",
                            roleColorHex = "#E5484D",
                            actionKind = "kill",
                            targetIds = new[] { "p3" },
                            lockedIn = false
                        }
                    }
                },
                players = new[]
                {
                    new GamePlayerView
                    {
                        id = "p2",
                        name = "Bea",
                        isMafiaTeammate = true,
                        roleId = "lady",
                        roleName = "Lady",
                        roleColorHex = "#B983FF"
                    }
                }
            };

            GameSnapshot copy = JsonUtility.FromJson<GameSnapshot>(JsonUtility.ToJson(snap));
            copy.Normalize();
            Assert.AreEqual("p3", copy.youTrustId);
            Assert.AreEqual("p4", copy.youDistrustId);
            Assert.IsNotNull(copy.teamBoard);
            Assert.AreEqual(1, copy.teamBoard.rows.Length);
            Assert.AreEqual("p1", copy.teamBoard.rows[0].playerId);
            Assert.AreEqual("kill", copy.teamBoard.rows[0].actionKind);
            CollectionAssert.AreEqual(new[] { "p3" }, copy.teamBoard.rows[0].targetIds);
            Assert.IsFalse(copy.teamBoard.rows[0].lockedIn);
            Assert.AreEqual("lady", copy.players[0].roleId);
            Assert.AreEqual("Lady", copy.players[0].roleName);
            Assert.IsTrue(copy.players[0].isMafiaTeammate);

            // Nothing is invented for snapshots where the board or check-in does not apply.
            var empty = JsonUtility.FromJson<GameSnapshot>("{\"phase\":\"day\",\"players\":[{\"id\":\"p1\"}]}");
            empty.Normalize();
            Assert.IsNull(empty.teamBoard);
            Assert.IsNull(empty.youTrustId);
            Assert.IsNull(empty.youDistrustId);
            Assert.AreEqual(string.Empty, empty.players[0].roleName);
            Assert.AreEqual(string.Empty, empty.players[0].roleId);

            var blankBoard = JsonUtility.FromJson<GameSnapshot>("{\"phase\":\"night\",\"teamBoard\":{}}");
            blankBoard.Normalize();
            Assert.IsNull(blankBoard.teamBoard, "An empty board collapses to null.");
        }
    }
}
