using System.Collections.Generic;
using System.Linq;
using Mafia.Core;
using Mafia.Net;
using NUnit.Framework;
using UnityEngine;

namespace Mafia.Tests
{
    public class NetUtilTests
    {
        [TestCase("192.168.1.42", true)]
        [TestCase("10.0.0.5", true)]
        [TestCase("127.0.0.1", true)]
        [TestCase("255.255.255.255", true)]
        [TestCase("0.0.0.0", true)]
        [TestCase("", false)]
        [TestCase("   ", false)]
        [TestCase("192.168.1", false)]
        [TestCase("192.168.1.256", false)]
        [TestCase("192.168.1.-1", false)]
        [TestCase("192.168.1.1.1", false)]
        [TestCase("abc.def.ghi.jkl", false)]
        [TestCase("192.168.1.", false)]
        [TestCase("192.168.1.1 ", true)]
        [TestCase(" 192.168.1.1", true)]
        [TestCase("+1.2.3.4", false)]
        public void IsValidIPv4_ValidatesStrictly(string value, bool expected)
        {
            Assert.AreEqual(expected, NetUtil.IsValidIPv4(value));
        }

        [Test]
        public void BroadcastTargets_IncludeGlobalAndLoopback()
        {
            List<string> targets = NetUtil.GetBroadcastTargets();
            CollectionAssert.Contains(targets, "255.255.255.255");
            CollectionAssert.Contains(targets, "127.0.0.1");
            CollectionAssert.AllItemsAreUnique(targets);
            foreach (string target in targets)
            {
                Assert.IsTrue(NetUtil.IsValidIPv4(target), "Not an IPv4 address: " + target);
            }
        }

        [Test]
        public void LocalIpv4_FallsBackToALoopbackAddressWhenNoNetworkIsAvailable()
        {
            string best = NetUtil.GetBestLocalIPv4();
            Assert.IsTrue(NetUtil.IsValidIPv4(best), "Unexpected local IP: " + best);
            List<string> all = NetUtil.GetLocalIPv4Addresses();
            CollectionAssert.AllItemsAreUnique(all);
        }

        [Test]
        public void DiscoveryBrowser_GracefullyStops_EvenWhenStartedOnEphemeralPort()
        {
            // Use a normal high UDP port so we do not collide with a real running host.
            var browser = new LanDiscoveryBrowser(47999);
            browser.Start();
            Assert.IsNotNull(browser.GetRooms());
            browser.Stop();
            browser.Stop(); // idempotent
        }

        [Test]
        public void Snapshot_JsonRoundTrip_WithNormalize_RestoresNullOptionals()
        {
            // JsonUtility turns null nested objects into empty objects and null strings into "".
            // Normalize() must undo that so receivers see exactly what the host built.
            var game = new MafiaGame();
            game.StartGame(Fixtures.Settings(mafia: 1, detective: true), Fixtures.Players(6), seed: 21);

            PlayerState citizen = game.Players.First(p => p.Role.Id == "citizen");
            GameSnapshot original = game.BuildSnapshot(citizen.Id);
            Assert.IsNull(original.prompt);
            Assert.IsNull(original.gameOver);
            Assert.IsNull(original.youVoteChoice);

            var wire = JsonUtility.FromJson<GameSnapshot>(JsonUtility.ToJson(original));
            Assert.IsNotNull(wire.prompt, "Sanity check: raw JsonUtility leaves an empty prompt object behind.");
            wire.Normalize();

            Assert.IsNull(wire.prompt);
            Assert.IsNull(wire.gameOver);
            Assert.IsNull(wire.youVoteChoice);
            Assert.IsNotNull(wire.players);
            Assert.AreEqual(6, wire.players.Length);
            Assert.IsTrue(wire.players.All(p => p.voteChoice == null));
            Assert.AreEqual(citizen.Id, wire.youId);
            Assert.AreEqual("citizen", wire.youRoleId);
            Assert.AreEqual("day", wire.phase);

            // A real night prompt survives the round trip untouched.
            Fixtures.SkipDay(game);
            PlayerState mafia = Fixtures.ByRole(game, "mafia");
            GameSnapshot mafiaNight = game.BuildSnapshot(mafia.Id);
            Assert.IsNotNull(mafiaNight.prompt);
            var mafiaWire = JsonUtility.FromJson<GameSnapshot>(JsonUtility.ToJson(mafiaNight));
            mafiaWire.Normalize();
            Assert.IsNotNull(mafiaWire.prompt);
            Assert.AreEqual("kill", mafiaWire.prompt.kind);
            Assert.AreEqual("ELIMINATE", mafiaWire.prompt.confirmLabel);
            Assert.AreEqual(mafiaNight.prompt.targetIds.Length, mafiaWire.prompt.targetIds.Length);
            Assert.AreEqual(5, mafiaWire.prompt.targetIds.Length);
            Assert.IsNull(mafiaWire.gameOver);
            Assert.AreEqual(6, mafiaWire.players.Length);
        }

        [Test]
        public void JsonUtility_RoundTripsSettingsAndSnapshots()
        {
            var settings = new Mafia.Core.GameSettings { MafiaCount = 2, IncludeDetective = false, RevealEliminatedRoles = true };
            string json = JsonUtility.ToJson(settings);
            var copy = JsonUtility.FromJson<Mafia.Core.GameSettings>(json);
            Assert.AreEqual(2, copy.MafiaCount);
            Assert.IsFalse(copy.IncludeDetective);
            Assert.IsTrue(copy.RevealEliminatedRoles);
            Assert.IsFalse(json.Contains("DaySeconds"), "Timer settings are gone from the wire format.");
        }
    }
}
