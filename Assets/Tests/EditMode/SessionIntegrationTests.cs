using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Mafia.App;
using Mafia.Core;
using Mafia.Net;
using NUnit.Framework;

namespace Mafia.Tests
{
    /// <summary>
    /// End-to-end tests over real loopback sockets: one HostSession, several
    /// ClientSession instances, pumped on the test thread like Update() would.
    /// Discovery is disabled (port 0) and TCP uses an ephemeral port.
    /// </summary>
    public class SessionIntegrationTests
    {
        private sealed class Harness : IDisposable
        {
            public readonly ClientSession Session = new ClientSession();
            public LobbyStateDto Lobby;
            public GameSnapshot Snapshot;
            public string JoinError;
            public string ClosedReason;
            public string DisconnectedReason;
            public readonly List<string> Errors = new List<string>();

            public Harness(int port, string name)
            {
                Session.LobbyUpdated += l =>
                {
                    Lobby = l;
                    Snapshot = null; // mirrors ClientSession: a lobby update clears the last game snapshot
                };
                Session.SnapshotUpdated += s => Snapshot = s;
                Session.JoinFailed += r => JoinError = r;
                Session.RoomClosed += r => ClosedReason = r;
                Session.Disconnected += r => DisconnectedReason = r;
                Session.ErrorNotice += e => Errors.Add(e);
                Session.Connect("127.0.0.1", port, name);
            }

            public void Tick(float dt)
            {
                Session.Tick(dt);
            }

            public void Dispose()
            {
                try { Session.Leave(); } catch { }
            }
        }

        private static bool PumpUntil(HostSession host, Func<bool> condition, int timeoutMs, params Harness[] clients)
        {
            var sw = Stopwatch.StartNew();
            while (true)
            {
                host.Tick(0.005f);
                if (clients != null)
                {
                    foreach (Harness c in clients) c?.Tick(0.005f);
                }
                if (condition()) return true;
                if (sw.ElapsedMilliseconds > timeoutMs) return false;
                Thread.Sleep(5);
            }
        }

        private static bool SubmitVoteAs(HostSession host, IEnumerable<Harness> clients, string actorId, string choice, out string error)
        {
            error = null;
            if (host.PlayerId == actorId) return host.SubmitVote(choice, out error);
            Harness c = clients.First(x => x.Session.PlayerId == actorId);
            if (!c.Session.SendVote(choice))
            {
                error = "Client is not connected.";
                return false;
            }
            return true;
        }

        private static bool SubmitNightAs(HostSession host, IEnumerable<Harness> clients, string actorId, string[] targets, out string error)
        {
            error = null;
            if (host.PlayerId == actorId) return host.SubmitNightAction(targets, out error);
            Harness c = clients.First(x => x.Session.PlayerId == actorId);
            if (!c.Session.SendNightAction(targets))
            {
                error = "Client is not connected.";
                return false;
            }
            return true;
        }

        private static bool SubmitDraftAs(HostSession host, IEnumerable<Harness> clients, string actorId, string[] targets, out string error)
        {
            error = null;
            if (host.PlayerId == actorId) return host.SubmitNightDraft(targets, out error);
            Harness c = clients.First(x => x.Session.PlayerId == actorId);
            if (!c.Session.SendNightDraft(targets))
            {
                error = "Client is not connected.";
                return false;
            }
            return true;
        }

        private static bool SubmitNoteAs(HostSession host, IEnumerable<Harness> clients, string actorId, string trustId, string distrustId, out string error)
        {
            error = null;
            if (host.PlayerId == actorId) return host.SubmitNightNote(trustId, distrustId, out error);
            Harness c = clients.First(x => x.Session.PlayerId == actorId);
            if (!c.Session.SendNightNote(trustId, distrustId))
            {
                error = "Client is not connected.";
                return false;
            }
            return true;
        }

        private static bool SubmitNoteAddAs(HostSession host, IEnumerable<Harness> clients, string actorId, bool trust, string targetId, out string error)
        {
            error = null;
            if (host.PlayerId == actorId) return host.SubmitNoteAdd(trust, targetId, out error);
            Harness c = clients.First(x => x.Session.PlayerId == actorId);
            if (!c.Session.SendNoteAdd(trust, targetId))
            {
                error = "Client is not connected.";
                return false;
            }
            return true;
        }

        [Test]
        public void Lobby_PlayersAndSettings_AreSharedWithEveryone()
        {
            var host = new HostSession(0, 0);
            LobbyStateDto hostLobby = null;
            host.LobbyUpdated += l => hostLobby = l;
            var clients = new List<Harness>();

            try
            {
                Assert.IsTrue(host.Start("Host", out string error), error);
                Assert.IsTrue(host.TcpPort > 0);
                Assert.IsFalse(string.IsNullOrEmpty(host.RoomCode));
                Assert.AreEqual(6, host.RoomCode.Length);

                var ava = new Harness(host.TcpPort, "Ava"); clients.Add(ava);
                var ben = new Harness(host.TcpPort, "Ben"); clients.Add(ben);
                var cara = new Harness(host.TcpPort, "Cara"); clients.Add(cara);
                Harness[] group = clients.ToArray();

                Assert.IsTrue(PumpUntil(host, () => hostLobby != null && hostLobby.players.Length == 4 &&
                    group.All(c => c.Lobby != null && c.Lobby.players.Length == 4), 8000, group), "All clients should receive the lobby state.");

                // Everyone sees the same room, the same player list and the same initial settings.
                Assert.AreEqual(host.RoomCode, ava.Lobby.roomCode);
                Assert.AreEqual(host.RoomCode, ben.Lobby.roomCode);
                Assert.AreEqual(host.RoomCode, cara.Lobby.roomCode);
                CollectionAssert.AreEquivalent(new[] { "Host", "Ava", "Ben", "Cara" }, hostLobby.players.Select(p => p.name).ToList());
                Assert.AreEqual(host.PlayerId, hostLobby.players.Single(p => p.isHost).id);
                Assert.IsTrue(hostLobby.players.All(p => p.connected));
                Assert.AreEqual(4, hostLobby.players.Select(p => p.id).Distinct().Count(), "Player ids must be unique.");
                Assert.IsTrue(hostLobby.canStart, hostLobby.startBlockedReason);
                Assert.AreEqual(GameConstants.MinPlayers, hostLobby.minPlayers);
                Assert.AreEqual(GameConstants.MaxPlayers, hostLobby.maxPlayers);
                Assert.AreEqual(GameSettings.MaxMafiaFor(4), hostLobby.maxMafia);

                foreach (Harness c in group)
                {
                    CollectionAssert.AreEquivalent(new[] { "Host", "Ava", "Ben", "Cara" }, c.Lobby.players.Select(p => p.name).ToList());
                    Assert.AreEqual(1, c.Lobby.settings.MafiaCount);
                    Assert.IsTrue(c.Lobby.settings.IncludeDetective);
                    Assert.IsFalse(c.Lobby.settings.RevealEliminatedRoles);
                    Assert.IsTrue(c.Lobby.canStart);
                    Assert.IsFalse(string.IsNullOrEmpty(c.Session.PlayerId));
                    Assert.AreEqual(ClientState.Connected, c.Session.State);
                }

                // A duplicate name (case-insensitive) is rejected with a readable reason.
                var dup = new Harness(host.TcpPort, "ava"); clients.Add(dup);
                Harness[] withDup = clients.ToArray();
                Assert.IsTrue(PumpUntil(host, () => dup.JoinError != null, 4000, withDup), "Duplicate name should be rejected.");
                StringAssert.Contains("already taken", dup.JoinError);
                Assert.AreEqual(4, hostLobby.players.Length);

                // Host edits settings: every client sees the update live.
                var settings = new GameSettings { MafiaCount = 1, IncludeDetective = false, IncludeDoctor = true, IncludeJournalist = true, RevealEliminatedRoles = true };
                Assert.IsTrue(host.UpdateSettings(settings, out error), error);
                Assert.IsTrue(PumpUntil(host, () => group.All(c => c.Lobby != null && !c.Lobby.settings.IncludeDetective &&
                    c.Lobby.settings.IncludeDoctor && c.Lobby.settings.IncludeJournalist &&
                    c.Lobby.settings.RevealEliminatedRoles), 4000, group),
                    "Settings changes should be broadcast to clients.");
                Assert.AreEqual(1, hostLobby.settings.MafiaCount);
                Assert.IsFalse(hostLobby.settings.IncludeDetective);
                Assert.IsTrue(hostLobby.settings.IncludeDoctor);
                Assert.IsTrue(hostLobby.settings.IncludeJournalist);
                Assert.IsFalse(hostLobby.settings.IncludeLady);
                Assert.IsTrue(hostLobby.settings.RevealEliminatedRoles);

                // Out-of-range values are clamped before they reach anybody.
                var wild = new GameSettings { MafiaCount = 99, IncludeDetective = true, RevealEliminatedRoles = false };
                Assert.IsTrue(host.UpdateSettings(wild, out error), error);
                Assert.AreEqual(GameSettings.MaxMafiaFor(4), hostLobby.settings.MafiaCount);
                Assert.IsTrue(hostLobby.settings.IncludeDetective);
                Assert.IsFalse(hostLobby.settings.IncludeDoctor);
                Assert.IsFalse(hostLobby.settings.IncludeJournalist);
                Assert.IsFalse(hostLobby.settings.RevealEliminatedRoles);
                Assert.IsTrue(PumpUntil(host, () => group.All(c => c.Lobby != null && c.Lobby.settings.MafiaCount == 1 &&
                    c.Lobby.settings.IncludeDetective && !c.Lobby.settings.RevealEliminatedRoles), 4000, group));

                // Host can kick a player: that client is notified and removed everywhere.
                string caraId = cara.Session.PlayerId;
                Assert.IsTrue(host.KickPlayer(caraId, out error), error);
                Assert.IsTrue(PumpUntil(host, () => cara.ClosedReason != null && hostLobby.players.Length == 3 &&
                    ava.Lobby.players.Length == 3 && ben.Lobby.players.Length == 3, 4000, group), "Kicked client should be told and removed.");
                StringAssert.Contains("removed", cara.ClosedReason);
                Assert.AreEqual(ClientState.Closed, cara.Session.State);
                CollectionAssert.DoesNotContain(ava.Lobby.players.Select(p => p.name).ToList(), "Cara");

                // With 3 players the host cannot start; the reason is visible to everyone's lobby state.
                Assert.IsFalse(hostLobby.canStart);
                Assert.IsNotNull(hostLobby.startBlockedReason);
                Assert.IsFalse(host.StartGame(out error));
                StringAssert.Contains("4 players", error);

                // A client leaving voluntarily updates the host and the remaining client.
                ben.Session.Leave();
                Assert.IsTrue(PumpUntil(host, () => hostLobby.players.Length == 2 && ava.Lobby.players.Length == 2, 4000, group));
                CollectionAssert.AreEquivalent(new[] { "Host", "Ava" }, hostLobby.players.Select(p => p.name).ToList());

                // Removing the host is not possible, and unknown ids are reported.
                Assert.IsFalse(host.KickPlayer(host.PlayerId, out error));
                Assert.IsFalse(host.KickPlayer("nobody", out error));
                Assert.IsEmpty(ava.Errors);
                Assert.IsEmpty(ben.Errors);
            }
            finally
            {
                host.Close();
                foreach (Harness c in clients) c.Dispose();
            }
        }

        [Test]
        public void FullMatch_Join_Start_DayVote_NightKill_GameOver_AndRematch()
        {
            var host = new HostSession(0, 0);
            LobbyStateDto hostLobby = null;
            GameSnapshot hostSnap = null;
            host.LobbyUpdated += l => hostLobby = l;
            host.SnapshotUpdated += s => hostSnap = s;
            var clients = new List<Harness>();

            try
            {
                Assert.IsTrue(host.Start("Host", out string error), error);
                var ava = new Harness(host.TcpPort, "Ava"); clients.Add(ava);
                var ben = new Harness(host.TcpPort, "Ben"); clients.Add(ben);
                var cara = new Harness(host.TcpPort, "Cara"); clients.Add(cara);
                Harness[] group = clients.ToArray();

                Assert.IsTrue(PumpUntil(host, () => hostLobby != null && hostLobby.players.Length == 4 &&
                    group.All(c => c.Lobby != null && c.Lobby.players.Length == 4), 8000, group), "Clients should join the lobby.");

                var settings = new GameSettings { MafiaCount = 1, IncludeDetective = true, RevealEliminatedRoles = true };
                Assert.IsTrue(host.UpdateSettings(settings, out error), error);
                Assert.IsTrue(PumpUntil(host, () => group.All(c => c.Lobby != null && c.Lobby.settings.RevealEliminatedRoles), 4000, group));

                // Start: host + every client receive their own personalized Day 1 snapshot.
                Assert.IsTrue(host.StartGame(out error), error);
                Assert.IsNotNull(hostSnap);
                Assert.AreEqual("day", hostSnap.phase);
                Assert.IsTrue(PumpUntil(host, () => hostSnap.phase == "day" &&
                    group.All(c => c.Snapshot != null && c.Snapshot.phase == "day"), 4000, group), "Day snapshots should reach every client.");

                Func<string, GameSnapshot> snapOf = id =>
                {
                    if (hostSnap != null && hostSnap.youId == id) return hostSnap;
                    return group.Select(c => c.Snapshot).FirstOrDefault(s => s != null && s.youId == id);
                };

                var daySnaps = new List<GameSnapshot> { hostSnap };
                daySnaps.AddRange(group.Select(c => c.Snapshot));
                Assert.AreEqual(4, daySnaps.Select(s => s.youId).Distinct().Count());
                Assert.AreEqual(4, daySnaps.Select(s => s.youId).Distinct().Count(id => !string.IsNullOrEmpty(id)));
                CollectionAssert.AreEquivalent(new[] { "mafia", "detective", "citizen", "citizen" },
                    daySnaps.Select(s => s.youRoleId).ToList(), "Classic trio: 1 Mafia, 1 Detective, 2 Citizens.");

                foreach (GameSnapshot s in daySnaps)
                {
                    Assert.AreEqual(4, s.players.Length);
                    Assert.AreEqual(4, s.aliveCount);
                    Assert.IsTrue(s.players.All(p => string.IsNullOrEmpty(p.roleId) && string.IsNullOrEmpty(p.roleName)),
                        "Other players' roles must stay hidden during the game.");
                    Assert.AreEqual(s.youId == host.PlayerId, s.canEndDay, "Only the host may end the day early.");
                    Assert.AreEqual(0, s.notes.Length);
                }

                GameSnapshot mafiaSnap = daySnaps.Single(s => s.youRoleId == "mafia");
                GameSnapshot detectiveSnap = daySnaps.Single(s => s.youRoleId == "detective");
                string mafiaId = mafiaSnap.youId;
                string detectiveId = detectiveSnap.youId;
                Assert.AreEqual("Mafia", mafiaSnap.youTeam);
                Assert.AreEqual(0, mafiaSnap.teammateIds.Length, "A lone Mafia has no teammates.");
                Assert.IsFalse(mafiaSnap.players.Any(p => p.isMafiaTeammate));

                // ---- Day 1: everybody skips -> Night 1
                Assert.IsTrue(host.SubmitVote(GameConstants.SkipVote, out error), error);
                foreach (Harness c in group) Assert.IsTrue(c.Session.SendVote(GameConstants.SkipVote));
                Assert.IsTrue(PumpUntil(host, () => hostSnap.phase == "night" && group.All(c => c.Snapshot != null && c.Snapshot.phase == "night"), 4000, group),
                    "Night should fall once everyone has voted.");
                Assert.AreEqual(1, hostSnap.dayNumber);
                Assert.AreEqual(4, hostSnap.aliveCount);

                // Prompts are personalized: Mafia and Detective act, Citizens rest.
                mafiaSnap = snapOf(mafiaId);
                detectiveSnap = snapOf(detectiveId);
                Assert.IsNotNull(mafiaSnap.prompt);
                Assert.AreEqual("kill", mafiaSnap.prompt.kind);
                Assert.AreEqual(3, mafiaSnap.prompt.targetIds.Length);
                CollectionAssert.DoesNotContain(mafiaSnap.prompt.targetIds, mafiaId);
                Assert.IsNotNull(detectiveSnap.prompt);
                Assert.AreEqual("investigate", detectiveSnap.prompt.kind);
                Assert.AreEqual(3, detectiveSnap.prompt.targetIds.Length);
                CollectionAssert.DoesNotContain(detectiveSnap.prompt.targetIds, detectiveId);
                foreach (GameSnapshot s in daySnaps.Where(s => s.youRoleId == "citizen"))
                {
                    GameSnapshot cs = snapOf(s.youId);
                    Assert.IsNull(cs.prompt, "Citizens have no night prompt. id=" + s.youId + " host=" + host.PlayerId + " snapYou=" + cs.youId + " role=" + cs.youRoleId + " prompt=" + (cs.prompt == null ? "null" : cs.prompt.kind + "/" + cs.prompt.title + "/" + string.Join(",", cs.prompt.targetIds)));
                }

                var players = hostSnap.players;
                string victimId = players.Select(p => p.id).First(id => id != mafiaId && id != detectiveId);

                // The night waits for the Detective after the Mafia has chosen.
                Assert.IsTrue(SubmitNightAs(host, group, mafiaId, new[] { victimId }, out error), error);
                Assert.IsTrue(PumpUntil(host, () =>
                {
                    GameSnapshot s = snapOf(mafiaId);
                    return s.phase == "night" && s.prompt != null && s.prompt.alreadyActed && s.prompt.submittedTargetIds.Length == 1 && s.prompt.submittedTargetIds[0] == victimId;
                }, 4000, group), "Mafia action should be acknowledged.");
                Assert.AreEqual("night", hostSnap.phase, "Night must not resolve before the Detective acts.");

                Assert.IsTrue(SubmitNightAs(host, group, detectiveId, new[] { mafiaId }, out error), error);
                Assert.IsTrue(PumpUntil(host, () => hostSnap.phase == "day" && hostSnap.dayNumber == 2 &&
                    group.All(c => c.Snapshot != null && c.Snapshot.phase == "day" && c.Snapshot.dayNumber == 2), 4000, group),
                    "Dawn of Day 2 should arrive after both night roles acted.");

                // Dawn results
                Assert.IsFalse(hostSnap.players.Single(p => p.id == victimId).alive);
                Assert.AreEqual(3, hostSnap.aliveCount);
                Assert.IsTrue(hostSnap.feed.Any(f => f.text.Contains("found dead at dawn")), "Feed should report the night death.");
                Assert.IsTrue(hostSnap.feed.Any(f => f.text.Contains("Their role was Citizen")), "Reveal-everyone's roles on death reveals the victim's role.");

                GameSnapshot det = snapOf(detectiveId);
                Assert.AreEqual(1, det.notes.Length, "The Detective should receive exactly one notebook note.");
                StringAssert.Contains("Night 1", det.notes[0]);
                StringAssert.Contains("IS MAFIA", det.notes[0]);
                foreach (GameSnapshot s in daySnaps.Where(s => s.youId != detectiveId))
                {
                    Assert.AreEqual(0, snapOf(s.youId).notes.Length, "Only the Detective sees the notebook.");
                }
                Assert.AreEqual(0, snapOf(mafiaId).notes.Length);
                Assert.IsNull(snapOf(detectiveId).prompt, "No night prompt during the day.");

                // ---- Day 2: Detective + surviving Citizen vote out the Mafia
                string citizenId = players.Select(p => p.id).First(id => id != mafiaId && id != detectiveId && id != victimId);
                Assert.IsTrue(SubmitVoteAs(host, group, detectiveId, mafiaId, out error), error);
                Assert.IsTrue(SubmitVoteAs(host, group, citizenId, mafiaId, out error), error);
                Assert.IsTrue(SubmitVoteAs(host, group, mafiaId, detectiveId, out error), error);
                Assert.IsTrue(PumpUntil(host, () => hostSnap.phase == "gameover" &&
                    group.All(c => c.Snapshot != null && c.Snapshot.phase == "gameover"), 4000, group),
                    "The Mafia should be voted out and the game should end.");

                var endSnaps = new List<GameSnapshot> { hostSnap };
                endSnaps.AddRange(group.Select(c => c.Snapshot));
                foreach (GameSnapshot s in endSnaps)
                {
                    Assert.IsNotNull(s.gameOver);
                    Assert.AreEqual("town", s.gameOver.winner);
                    Assert.AreEqual("TOWN WINS", s.gameOver.title);
                    Assert.AreEqual(4, s.gameOver.reveals.Length, "Every role is revealed at game over.");
                    Assert.IsTrue(s.gameOver.reveals.All(r => !string.IsNullOrEmpty(r.roleName)));
                    Assert.AreEqual(1, s.gameOver.reveals.Count(r => r.roleName == "Mafia"));
                    Assert.AreEqual(1, s.gameOver.reveals.Count(r => r.roleName == "Detective"));
                    Assert.AreEqual(2, s.gameOver.reveals.Count(r => r.roleName == "Citizen"));
                    Assert.IsFalse(s.canEndDay);
                    Assert.AreEqual(2, s.aliveCount, "The Mafia was voted out on Day 2, leaving two survivors.");
                }
                Assert.IsFalse(snapOf(mafiaId).youAlive);
                Assert.IsTrue(snapOf(mafiaId).gameOver.reveals.Single(r => r.isYou && r.team == "Mafia").alive == false);

                foreach (Harness c in group) Assert.IsEmpty(c.Errors, "No client should have received an error notice.");

                // ---- Rematch: host returns everyone to the lobby, then starts a fresh match
                Assert.IsTrue(host.ReturnToLobby(out error), error);
                Assert.IsTrue(PumpUntil(host, () => hostLobby != null && hostLobby.players.Length == 4 &&
                    group.All(c => c.Lobby != null && c.Lobby.players.Length == 4 && c.Snapshot == null), 4000, group),
                    "Returning to the lobby should restore the room for everyone.");
                Assert.IsTrue(hostLobby.canStart, hostLobby.startBlockedReason);
                Assert.IsNull(host.HostSnapshot, "Host snapshot is cleared when the match is over and everyone is back in the lobby.");

                Assert.IsTrue(host.StartGame(out error), error);
                Assert.IsTrue(PumpUntil(host, () => hostSnap != null && hostSnap.phase == "day" && hostSnap.dayNumber == 1 &&
                    group.All(c => c.Snapshot != null && c.Snapshot.phase == "day" && c.Snapshot.dayNumber == 1), 4000, group),
                    "The rematch should start on Day 1 with fresh snapshots.");
                Assert.AreEqual(4, hostSnap.aliveCount);
                Assert.IsTrue(hostSnap.players.All(p => p.alive && p.connected));
            }
            finally
            {
                host.Close();
                foreach (Harness c in clients) c.Dispose();
            }
        }

        [Test]
        public void TeamBoard_And_NightNotebook_AreSyncedPrivately()
        {
            var host = new HostSession(0, 0);
            LobbyStateDto hostLobby = null;
            GameSnapshot hostSnap = null;
            host.LobbyUpdated += l => hostLobby = l;
            host.SnapshotUpdated += s => hostSnap = s;
            var clients = new List<Harness>();

            try
            {
                Assert.IsTrue(host.Start("Host", out string error), error);
                var ava = new Harness(host.TcpPort, "Ava"); clients.Add(ava);
                var ben = new Harness(host.TcpPort, "Ben"); clients.Add(ben);
                var cara = new Harness(host.TcpPort, "Cara"); clients.Add(cara);
                var dan = new Harness(host.TcpPort, "Dan"); clients.Add(dan);
                Harness[] group = clients.ToArray();

                Assert.IsTrue(PumpUntil(host, () => hostLobby != null && hostLobby.players.Length == 5 &&
                    group.All(c => c.Lobby != null && c.Lobby.players.Length == 5), 8000, group), "Five players should gather in the lobby.");

                // 5 players with 1 Mafia + Lady + 3 Citizens is a legal bad-team setup.
                var settings = new GameSettings { MafiaCount = 1, IncludeDetective = false, IncludeLady = true };
                Assert.IsTrue(host.UpdateSettings(settings, out error), error);
                Assert.IsTrue(PumpUntil(host, () => group.All(c => c.Lobby != null && c.Lobby.settings.IncludeLady), 4000, group));
                Assert.IsTrue(hostLobby.canStart, hostLobby.startBlockedReason);

                Assert.IsTrue(host.StartGame(out error), error);
                Assert.IsTrue(PumpUntil(host, () => hostSnap != null && hostSnap.phase == "day" &&
                    group.All(c => c.Snapshot != null && c.Snapshot.phase == "day"), 4000, group),
                    "Day 1 snapshots should reach everyone.");

                Func<string, GameSnapshot> snapOf = id =>
                {
                    if (hostSnap != null && hostSnap.youId == id) return hostSnap;
                    return group.Select(c => c.Snapshot).FirstOrDefault(s => s != null && s.youId == id);
                };

                var daySnaps = new List<GameSnapshot> { hostSnap };
                daySnaps.AddRange(group.Select(c => c.Snapshot));
                Assert.AreEqual(5, daySnaps.Select(s => s.youId).Distinct().Count());
                CollectionAssert.AreEquivalent(new[] { "mafia", "lady", "citizen", "citizen", "citizen" },
                    daySnaps.Select(s => s.youRoleId).ToList());
                Assert.IsTrue(daySnaps.All(s => s.teamBoard == null), "No team board during the day.");
                Assert.IsTrue(daySnaps.All(s => s.youTrustId == null && s.youDistrustId == null), "No night check-in answers during the day.");

                string mafiaId = daySnaps.Single(s => s.youRoleId == "mafia").youId;
                string ladyId = daySnaps.Single(s => s.youRoleId == "lady").youId;
                string[] citizenIds = daySnaps.Where(s => s.youRoleId == "citizen").Select(s => s.youId).ToArray();

                // ---- Day 1: everyone skips -> Night 1.
                Assert.IsTrue(host.SubmitVote(GameConstants.SkipVote, out error), error);
                foreach (Harness c in group) Assert.IsTrue(c.Session.SendVote(GameConstants.SkipVote));
                Assert.IsTrue(PumpUntil(host, () => hostSnap.phase == "night" &&
                    group.All(c => c.Snapshot != null && c.Snapshot.phase == "night"), 4000, group),
                    "Night should fall once everyone has voted.");

                // Only the bad team gets the board.
                Assert.IsNotNull(snapOf(mafiaId).teamBoard, "Mafia should see the team board.");
                Assert.IsNotNull(snapOf(ladyId).teamBoard, "Lady should see the team board.");
                Assert.AreEqual(2, snapOf(mafiaId).teamBoard.rows.Length);
                foreach (string id in citizenIds)
                {
                    Assert.IsNull(snapOf(id).teamBoard, "Citizens must not receive the bad-team board.");
                }

                // Mafia shares a tentative pick: the Lady sees it live, citizens never do.
                string victim = citizenIds[0];
                string silenced = citizenIds[1];
                Assert.IsTrue(SubmitDraftAs(host, group, mafiaId, new[] { victim }, out error), error);
                Assert.IsTrue(PumpUntil(host, () =>
                {
                    GameSnapshot s = snapOf(ladyId);
                    if (s == null || s.teamBoard == null || s.teamBoard.rows == null) return false;
                    TeamBoardRowView row = s.teamBoard.rows.FirstOrDefault(r => r.playerId == mafiaId);
                    return row != null && !row.lockedIn && row.targetIds != null && row.targetIds.Length == 1 && row.targetIds[0] == victim;
                }, 4000, group), "The Lady should see the Mafia's tentative pick.");
                Assert.IsNull(snapOf(citizenIds[2]).teamBoard, "Draft updates must not leak to the town.");

                // Lady shares her silence pick: the Mafia sees it live.
                Assert.IsTrue(SubmitDraftAs(host, group, ladyId, new[] { silenced }, out error), error);
                Assert.IsTrue(PumpUntil(host, () =>
                {
                    GameSnapshot s = snapOf(mafiaId);
                    if (s == null || s.teamBoard == null || s.teamBoard.rows == null) return false;
                    TeamBoardRowView row = s.teamBoard.rows.FirstOrDefault(r => r.playerId == ladyId);
                    return row != null && !row.lockedIn && row.targetIds != null && row.targetIds.Length == 1 && row.targetIds[0] == silenced;
                }, 4000, group), "The Mafia should see the Lady's tentative pick.");

                // A citizen's trust/distrust check-in is saved privately and never resolves the night.
                string thinker = citizenIds[2];
                string trusted = citizenIds[1];
                string distrusted = citizenIds[0];
                Assert.IsTrue(SubmitNoteAs(host, group, thinker, trusted, distrusted, out error), error);
                Assert.IsTrue(PumpUntil(host, () =>
                {
                    GameSnapshot s = snapOf(thinker);
                    return s != null && s.youTrustId == trusted && s.youDistrustId == distrusted;
                }, 4000, group), "The thinker should see their saved check-in.");
                Assert.IsNull(snapOf(mafiaId).youTrustId, "No one else may see a player's check-in.");
                Assert.IsNull(snapOf(mafiaId).youDistrustId);
                Assert.IsNull(snapOf(trusted).youTrustId);
                Assert.IsNull(snapOf(distrusted).youDistrustId);
                Assert.AreEqual("night", snapOf(thinker).phase, "A check-in must never resolve the night on its own.");

                // Mafia locks in; the Lady still sees the locked row and her own draft.
                Assert.IsTrue(SubmitNightAs(host, group, mafiaId, new[] { victim }, out error), error);
                Assert.IsTrue(PumpUntil(host, () =>
                {
                    GameSnapshot s = snapOf(ladyId);
                    if (s == null || s.teamBoard == null || s.teamBoard.rows == null) return false;
                    TeamBoardRowView row = s.teamBoard.rows.FirstOrDefault(r => r.playerId == mafiaId);
                    return row != null && row.lockedIn && row.targetIds.Length == 1 && row.targetIds[0] == victim;
                }, 4000, group), "Locked-in picks should show on the board.");
                GameSnapshot ladyNight = snapOf(ladyId);
                Assert.AreEqual("night", ladyNight.phase, "The night still waits for the Lady.");
                CollectionAssert.AreEqual(new[] { silenced },
                    ladyNight.teamBoard.rows.Single(r => r.playerId == ladyId).targetIds);

                // ---- The last actor (Lady) locks in -> dawn.
                Assert.IsTrue(SubmitNightAs(host, group, ladyId, new[] { silenced }, out error), error);
                Assert.IsTrue(PumpUntil(host, () => hostSnap.phase == "day" && hostSnap.dayNumber == 2 &&
                    group.All(c => c.Snapshot != null && c.Snapshot.phase == "day" && c.Snapshot.dayNumber == 2), 4000, group),
                    "Dawn should arrive once the Mafia and the Lady both acted.");

                GameSnapshot thinkerDay = snapOf(thinker);
                Assert.IsNull(thinkerDay.teamBoard, "The board is night-only.");
                Assert.IsNull(thinkerDay.youTrustId, "The check-in answers are cleared at dawn.");
                Assert.IsNull(thinkerDay.youDistrustId);
                string trustedName = thinkerDay.players.Single(p => p.id == trusted).name;
                string distrustedName = thinkerDay.players.Single(p => p.id == distrusted).name;
                Assert.AreEqual(2, thinkerDay.notes.Length);
                Assert.AreEqual("Night 1: You trusted " + trustedName + ".", thinkerDay.notes[0]);
                Assert.AreEqual("Night 1: You did not trust " + distrustedName + ".", thinkerDay.notes[1]);

                foreach (string id in new[] { mafiaId, ladyId, trusted, distrusted })
                {
                    Assert.AreEqual(0, snapOf(id).notes.Length, "Only the author sees the night notes.");
                }

                // The rest of the night resolved as usual: the victim died, the silenced target is marked.
                Assert.IsFalse(thinkerDay.players.Single(p => p.id == victim).alive);
                Assert.IsTrue(thinkerDay.players.Single(p => p.id == silenced).silenced);
                Assert.IsTrue(thinkerDay.feed.Any(f => f.text.Contains("has been silenced")));
                Assert.IsFalse(thinkerDay.feed.Any(f => f.text.Contains("You trusted") || f.text.Contains("You did not trust")), "Check-in answers are private.");

                foreach (Harness c in group) Assert.IsEmpty(c.Errors, "No client should have received an error notice.");
            }
            finally
            {
                host.Close();
                foreach (Harness c in clients) c.Dispose();
            }
        }

        [Test]
        public void NotebookNote_AnyPlayerCanAddPrivateNotesDuringDayAndNight()
        {
            var host = new HostSession(0, 0);
            LobbyStateDto hostLobby = null;
            GameSnapshot hostSnap = null;
            host.LobbyUpdated += l => hostLobby = l;
            host.SnapshotUpdated += s => hostSnap = s;
            var clients = new List<Harness>();

            try
            {
                Assert.IsTrue(host.Start("Host", out string error), error);
                var ava = new Harness(host.TcpPort, "Ava"); clients.Add(ava);
                var ben = new Harness(host.TcpPort, "Ben"); clients.Add(ben);
                var cara = new Harness(host.TcpPort, "Cara"); clients.Add(cara);
                Harness[] group = clients.ToArray();

                Assert.IsTrue(PumpUntil(host, () => hostLobby != null && hostLobby.players.Length == 4 &&
                    group.All(c => c.Lobby != null && c.Lobby.players.Length == 4), 8000, group));
                Assert.IsTrue(host.StartGame(out error), error);
                Assert.IsTrue(PumpUntil(host, () => hostSnap != null && hostSnap.phase == "day" &&
                    group.All(c => c.Snapshot != null && c.Snapshot.phase == "day"), 4000, group),
                    "Day 1 snapshots should reach everyone.");

                string hostId = host.PlayerId;
                string avaId = ava.Session.PlayerId;
                string benId = ben.Session.PlayerId;
                string caraId = cara.Session.PlayerId;
                Func<string, GameSnapshot> snapOf = id =>
                {
                    if (hostSnap != null && hostSnap.youId == id) return hostSnap;
                    return group.Select(c => c.Snapshot).FirstOrDefault(s => s != null && s.youId == id);
                };
                string hostName = hostSnap.players.Single(p => p.id == hostId).name;
                string benName = hostSnap.players.Single(p => p.id == benId).name;
                string caraName = hostSnap.players.Single(p => p.id == caraId).name;

                // Day: the host writes one note and a client writes another. Only the author sees each.
                Assert.IsTrue(SubmitNoteAddAs(host, group, hostId, false, benId, out error), error);
                Assert.IsTrue(PumpUntil(host, () => snapOf(hostId).notes.Length == 1, 4000, group),
                    "The host should receive their own note.");
                Assert.AreEqual("Day 1: You did not trust " + benName + ".", snapOf(hostId).notes[0]);

                Assert.IsTrue(SubmitNoteAddAs(host, group, avaId, true, hostId, out error), error);
                Assert.IsTrue(PumpUntil(host, () => snapOf(avaId).notes.Length == 1, 4000, group),
                    "A client should receive their own note snapshot.");
                Assert.AreEqual("Day 1: You trusted " + hostName + ".", snapOf(avaId).notes[0]);
                Assert.AreEqual("day", snapOf(avaId).phase, "A note must never end the day.");
                Assert.AreEqual(0, snapOf(benId).notes.Length, "Other players never see someone else's notes.");
                Assert.AreEqual(0, snapOf(caraId).notes.Length);

                // Night begins when everyone skips.
                Assert.IsTrue(host.SubmitVote(GameConstants.SkipVote, out error), error);
                foreach (Harness c in group) Assert.IsTrue(c.Session.SendVote(GameConstants.SkipVote));
                Assert.IsTrue(PumpUntil(host, () => hostSnap.phase == "night" &&
                    group.All(c => c.Snapshot != null && c.Snapshot.phase == "night"), 4000, group),
                    "Night should fall once everyone has voted.");

                // Night: any player, acting role or not, can add another note about a living player.
                int before = snapOf(benId).notes.Length;
                Assert.IsTrue(SubmitNoteAddAs(host, group, benId, true, caraId, out error), error);
                Assert.IsTrue(PumpUntil(host, () => snapOf(benId).notes.Length == before + 1, 4000, group),
                    "Any client can add a note during the night.");
                Assert.AreEqual("Night 1: You trusted " + caraName + ".", snapOf(benId).notes[before]);
                Assert.AreEqual("night", snapOf(benId).phase, "A note must never resolve the night by itself.");
                Assert.AreEqual(1, snapOf(hostId).notes.Length, "The night note stays private to Ben.");
                Assert.AreEqual(1, snapOf(avaId).notes.Length);
                Assert.AreEqual(0, snapOf(caraId).notes.Length);

                foreach (Harness c in group) Assert.IsEmpty(c.Errors, "No client should have received an error notice.");
            }
            finally
            {
                host.Close();
                foreach (Harness c in clients) c.Dispose();
            }
        }

        [Test]
        public void LateJoin_IsRejected_AndHostClosingRoom_NotifiesClients()
        {
            var host = new HostSession(0, 0);
            LobbyStateDto hostLobby = null;
            GameSnapshot hostSnap = null;
            host.LobbyUpdated += l => hostLobby = l;
            host.SnapshotUpdated += s => hostSnap = s;
            var clients = new List<Harness>();

            try
            {
                Assert.IsTrue(host.Start("Host", out string error), error);
                var ava = new Harness(host.TcpPort, "Ava"); clients.Add(ava);
                var ben = new Harness(host.TcpPort, "Ben"); clients.Add(ben);
                var cara = new Harness(host.TcpPort, "Cara"); clients.Add(cara);
                Harness[] group = clients.ToArray();

                Assert.IsTrue(PumpUntil(host, () => hostLobby != null && hostLobby.players.Length == 4 &&
                    group.All(c => c.Lobby != null && c.Lobby.players.Length == 4), 8000, group));
                Assert.IsTrue(host.StartGame(out error), error);
                Assert.IsTrue(PumpUntil(host, () => hostSnap != null && hostSnap.phase == "day" &&
                    group.All(c => c.Snapshot != null && c.Snapshot.phase == "day"), 4000, group));

                // Late joiners are turned away while a match is running.
                var late = new Harness(host.TcpPort, "Late"); clients.Add(late);
                Harness[] withLate = clients.ToArray();
                Assert.IsTrue(PumpUntil(host, () => late.JoinError != null, 4000, withLate), "Late join should be rejected.");
                StringAssert.Contains("in progress", late.JoinError);
                Assert.AreEqual(ClientState.Closed, late.Session.State);

                // A player who leaves mid-game stays in the game as disconnected, but no longer blocks voting.
                string caraId = cara.Session.PlayerId;
                cara.Session.Leave();
                Assert.IsTrue(PumpUntil(host, () =>
                {
                    GamePlayerView view = hostSnap.players.FirstOrDefault(p => p.id == caraId);
                    return view != null && !view.connected && view.alive && hostSnap.feed.Any(f => f.text.Contains("disconnected"));
                }, 4000, group), "Host should mark the leaving player as disconnected.");

                Assert.IsTrue(host.SubmitVote(GameConstants.SkipVote, out error), error);
                Assert.IsTrue(ava.Session.SendVote(GameConstants.SkipVote));
                Assert.IsTrue(ben.Session.SendVote(GameConstants.SkipVote));
                Assert.IsTrue(PumpUntil(host, () => hostSnap.phase == "night" &&
                    ava.Snapshot.phase == "night" && ben.Snapshot.phase == "night", 4000, group),
                    "Three connected players skipping should be enough to end the day.");
                Assert.AreEqual(4, hostSnap.aliveCount, "A disconnected player is still alive.");
                Assert.AreEqual(3, hostSnap.connectedCount);

                // Closing the room sends a friendly reason to everyone still connected.
                host.Close();
                Assert.IsTrue(PumpUntil(host, () => ava.ClosedReason != null && ben.ClosedReason != null, 4000, group),
                    "Clients should be told when the host closes the room.");
                StringAssert.Contains("host closed", ava.ClosedReason);
                StringAssert.Contains("host closed", ben.ClosedReason);
                Assert.AreEqual(ClientState.Closed, ava.Session.State);
            }
            finally
            {
                host.Close();
                foreach (Harness c in clients) c.Dispose();
            }
        }
    }
}
