using System;

namespace Mafia.Core
{
    /// <summary>Host-side state for one player. Never sent over the network directly.</summary>
    public sealed class PlayerState
    {
        public string Id;
        public string Name;
        public bool IsHost;
        public bool IsAlive = true;
        public bool IsConnected = true;
        public string RoleId;
        public string VoteChoice; // null = has not voted, "skip" = abstain, otherwise a player id
        public bool HasActedThisNight;
        public bool IsSilenced; // silenced by the Lady: cannot talk during the current day
        public string NightTargetId;
        public string NightTrustId;    // citizen check-in: trusted player id, or null when unset
        public string NightDistrustId; // citizen check-in: distrusted player id, or null when unset
        public readonly System.Collections.Generic.List<string> PrivateNotes = new System.Collections.Generic.List<string>();

        public RoleDefinition Role => RoleCatalog.Get(RoleId);
    }

    public sealed class FeedEntry
    {
        public int Id;
        public string Text;
        public string Tone; // day, night, death, vote, info, system, win
    }

    // ---------------------------------------------------------------------
    // Snapshot DTOs (JsonUtility-friendly public fields, no dictionaries).
    // A snapshot is built per viewer so private information cannot leak.
    // ---------------------------------------------------------------------

    [Serializable]
    public class GameSnapshot
    {
        public string phase = "day"; // "day", "night", "gameover"
        public int dayNumber = 1;
        public string youId;
        public string youRoleId;
        public string youRoleName;
        public string youRoleDescription;
        public string youRoleColorHex;
        public string youTeam;
        public bool youAlive;
        public bool youSilenced; // true while the Lady's silence applies to you today
        public bool revealRoles;
        public bool canEndDay;
        public int aliveCount;
        public int connectedCount;
        public string youVoteChoice; // null, "skip", or player id
        public string youTrustId;    // night check-in (Citizens only): trusted player id, or null
        public string youDistrustId; // night check-in (Citizens only): distrusted player id, or null
        public string[] teammateIds = new string[0];
        public string[] notes = new string[0];
        public GamePlayerView[] players = new GamePlayerView[0];
        public NightPromptView prompt;
        public TeamBoardView teamBoard; // night only: living bad-team members see each other's picks
        public GameFeedView[] feed = new GameFeedView[0];
        public GameOverView gameOver;

        /// <summary>
        /// Repairs the artifacts Unity's JsonUtility leaves behind on the receiving side:
        /// null nested objects come back as empty instances and null strings as "". Call
        /// this after deserializing a snapshot so receivers see the same shape the host built.
        /// &lt;/summary&gt;
        public void Normalize()
        {
            youVoteChoice = EmptyToNull(youVoteChoice);
            youTrustId = EmptyToNull(youTrustId);
            youDistrustId = EmptyToNull(youDistrustId);

            if (teamBoard != null)
            {
                TeamBoardRowView[] rows = teamBoard.rows ?? new TeamBoardRowView[0];
                foreach (TeamBoardRowView row in rows)
                {
                    if (row == null) continue;
                    row.playerId = row.playerId ?? string.Empty;
                    row.name = row.name ?? string.Empty;
                    row.roleName = row.roleName ?? string.Empty;
                    row.roleColorHex = row.roleColorHex ?? string.Empty;
                    row.actionKind = row.actionKind ?? string.Empty;
                    row.targetIds = row.targetIds ?? new string[0];
                }
                if (rows.Length == 0) teamBoard = null;
                else teamBoard.rows = rows;
            }

            if (prompt != null && string.IsNullOrEmpty(prompt.kind)) prompt = null;
            if (prompt != null)
            {
                prompt.title = prompt.title ?? string.Empty;
                prompt.confirmLabel = prompt.confirmLabel ?? string.Empty;
                prompt.targetIds = prompt.targetIds ?? new string[0];
                prompt.submittedTargetIds = prompt.submittedTargetIds ?? new string[0];
            }

            if (gameOver != null && string.IsNullOrEmpty(gameOver.title) && (gameOver.reveals == null || gameOver.reveals.Length == 0)) gameOver = null;
            if (gameOver != null)
            {
                gameOver.title = gameOver.title ?? string.Empty;
                gameOver.subtitle = gameOver.subtitle ?? string.Empty;
                gameOver.reveals = gameOver.reveals ?? new GameRevealView[0];
            }

            teammateIds = teammateIds ?? new string[0];
            notes = notes ?? new string[0];
            players = players ?? new GamePlayerView[0];
            foreach (GamePlayerView p in players)
            {
                if (p == null) continue;
                p.voteChoice = EmptyToNull(p.voteChoice);
                p.roleId = p.roleId ?? string.Empty;
                p.roleName = p.roleName ?? string.Empty;
                p.roleColorHex = p.roleColorHex ?? string.Empty;
            }
            feed = feed ?? new GameFeedView[0];
        }

        private static string EmptyToNull(string value)
        {
            return string.IsNullOrEmpty(value) ? null : value;
        }
    }

    [Serializable]
    public class GamePlayerView
    {
        public string id;
        public string name;
        public bool isHost;
        public bool alive;
        public bool connected;
        public bool isYou;
        public bool isMafiaTeammate;
        public int votesReceived;
        public string voteChoice; // null, "skip", or player id
        public bool silenced;   // silenced by the Lady for the current day
        public bool hasActed; // night action submitted this night
        public string roleId;   // populated for bad-team teammates and at game over
        public string roleName; // populated for bad-team teammates and at game over
        public string roleColorHex;
        public bool isMafia;    // populated for bad-team teammates and at game over
    }

    [Serializable]
    public class NightPromptView
    {
        public string kind; // "kill", "investigate", ...
        public string title;
        public string confirmLabel;
        public int minTargets = 1;
        public int maxTargets = 1;
        public string[] targetIds = new string[0];
        public bool alreadyActed;
        public string[] submittedTargetIds = new string[0];
    }

    /// <summary>One bad-team member's night pick on the shared live board.</summary>
    [Serializable]
    public class TeamBoardRowView
    {
        public string playerId;
        public string name;
        public string roleName;
        public string roleColorHex;
        public string actionKind; // "kill", "silence", ...
        public string[] targetIds = new string[0]; // tentative draft, or the locked pick
        public bool lockedIn;
    }

    /// <summary>Private night board shared only by living, connected Mafia-side players.</summary>
    [Serializable]
    public class TeamBoardView
    {
        public TeamBoardRowView[] rows = new TeamBoardRowView[0];
    }

    [Serializable]
    public class GameFeedView
    {
        public int id;
        public string text;
        public string tone;
    }

    [Serializable]
    public class GameOverView
    {
        public string winner; // "mafia" or "town"
        public string title;
        public string subtitle;
        public GameRevealView[] reveals = new GameRevealView[0];
    }

    [Serializable]
    public class GameRevealView
    {
        public string name;
        public string roleName;
        public string roleColorHex;
        public string team;
        public bool alive;
        public bool isYou;
    }
}
