using System.Collections.Generic;
using System.Linq;
using Mafia.Core;
using NUnit.Framework;

namespace Mafia.Tests
{
    internal static class Fixtures
    {
        public static List<PlayerState> Players(int count)
        {
            var list = new List<PlayerState>();
            for (int i = 1; i <= count; i++)
            {
                list.Add(new PlayerState
                {
                    Id = "p" + i,
                    Name = "Player" + i,
                    IsHost = i == 1,
                    IsAlive = true,
                    IsConnected = true
                });
            }
            return list;
        }

        public static GameSettings Settings(int mafia = 1, bool detective = false, bool reveal = false, bool doctor = false, bool journalist = false, bool lady = false)
        {
            return new GameSettings
            {
                MafiaCount = mafia,
                IncludeDetective = detective,
                IncludeDoctor = doctor,
                IncludeJournalist = journalist,
                IncludeLady = lady,
                RevealEliminatedRoles = reveal
            };
        }

        /// <summary>Every living, connected player skips. The last skip resolves the day.</summary>
        public static void SkipDay(MafiaGame game)
        {
            Assert.AreEqual(GamePhase.Day, game.Phase, "SkipDay expects the day phase.");
            foreach (PlayerState p in game.Players.Where(x => x.IsAlive && x.IsConnected).ToList())
            {
                if (game.Phase != GamePhase.Day) break;
                Assert.IsTrue(game.SubmitVote(p.Id, GameConstants.SkipVote, out string error), error);
            }
        }

        public static PlayerState ByRole(MafiaGame game, string roleId)
        {
            return game.Players.First(p => p.Role.Id == roleId);
        }
    }
}
