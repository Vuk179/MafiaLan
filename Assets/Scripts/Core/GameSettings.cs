using System;

namespace Mafia.Core
{
    /// <summary>Host-controlled rules. Serialized as part of LobbyState.</summary>
    [Serializable]
    public class GameSettings
    {
        public int MafiaCount = 1;
        public bool IncludeDetective = true;
        public bool IncludeDoctor = false;
        public bool IncludeJournalist = false;
        public bool IncludeLady = false;
        public bool RevealEliminatedRoles = false;

        public GameSettings Clone()
        {
            return new GameSettings
            {
                MafiaCount = MafiaCount,
                IncludeDetective = IncludeDetective,
                IncludeDoctor = IncludeDoctor,
                IncludeJournalist = IncludeJournalist,
                IncludeLady = IncludeLady,
                RevealEliminatedRoles = RevealEliminatedRoles
            };
        }

        public static int MaxMafiaFor(int playerCount)
        {
            if (playerCount < 2) return 1;
            return Math.Max(1, (playerCount - 1) / 2);
        }

        /// <summary>
        /// Maximum number of players on the Mafia side (killers plus the Lady) so the
        /// bad team always starts outnumbered: (players - 1) / 2.
        /// </summary>
        public static int MaxBadTeamFor(int playerCount)
        {
            if (playerCount < 2) return 0;
            return (playerCount - 1) / 2;
        }

        public static int ClampMafiaCount(int count, int playerCount)
        {
            return Math.Max(1, Math.Min(count, MaxMafiaFor(playerCount)));
        }

        /// <summary>Number of named special roles (everyone who is not a plain Citizen).</summary>
        public int SpecialRoleCount()
        {
            return MafiaCount + (IncludeDetective ? 1 : 0) + (IncludeDoctor ? 1 : 0) +
                   (IncludeJournalist ? 1 : 0) + (IncludeLady ? 1 : 0);
        }

        /// <summary>Forces every field into its legal range.</summary>
        public void Clamp()
        {
            if (MafiaCount < 1) MafiaCount = 1;
        }

        /// <summary>Returns null when a game can start with this player count, otherwise a player-facing reason.</summary>
        public string ValidateFor(int playerCount)
        {
            if (playerCount < GameConstants.MinPlayers)
                return "At least " + GameConstants.MinPlayers + " players are needed.";
            if (playerCount > GameConstants.MaxPlayers)
                return "Rooms are limited to " + GameConstants.MaxPlayers + " players.";
            if (MafiaCount < 1)
                return "There must be at least one Mafia.";
            if (MafiaCount > MaxMafiaFor(playerCount))
                return "Too many Mafia for " + playerCount + " players (max " + MaxMafiaFor(playerCount) + ").";

            // The Lady fights for the Mafia, so she counts toward the Mafia-side limit.
            if (IncludeLady && MafiaCount + 1 > MaxBadTeamFor(playerCount))
                return "Too many Mafia-side roles: max " + MaxBadTeamFor(playerCount) + " with the Lady.";

            if (SpecialRoleCount() > playerCount)
                return "Too many special roles for " + playerCount + " players.";
            return null;
        }

        public string FormatSummary()
        {
            return MafiaCount + " Mafia  ·  Detective " + (IncludeDetective ? "ON" : "OFF") +
                   "\nDoctor " + (IncludeDoctor ? "ON" : "OFF") +
                   "  ·  Journalist " + (IncludeJournalist ? "ON" : "OFF") +
                   "  ·  Lady " + (IncludeLady ? "ON" : "OFF") +
                   "\nEliminated roles " + (RevealEliminatedRoles ? "revealed" : "hidden");
        }
    }
}
