namespace Mafia.Core
{
    /// <summary>Which side a role fights for. Neutral is reserved for future solo roles.</summary>
    public enum Team
    {
        Town = 0,
        Mafia = 1,
        Neutral = 2
    }

    public enum GamePhase
    {
        Lobby = 0,
        Day = 1,
        Night = 2,
        GameOver = 3
    }

    /// <summary>
    /// The mechanic a role uses at night. Adding a new kind requires a matching
    /// <see cref="NightActionHandler"/> registered in the game's handler list.
    /// </summary>
    public enum NightActionKind
    {
        None = 0,
        Kill = 1,
        Protect = 2,
        CompareTeams = 3,
        Investigate = 4,
        Silence = 5
    }

    public enum DeathCause
    {
        Vote = 0,
        Night = 1
    }

    public static class GameConstants
    {
        // Bumped to 2 for Doctor / Journalist / Lady; 3 for the live team board and night notebook.
        public const string ProtocolVersion = "5";
        public const string AppVersion = "1.4.0";

        public const int TcpPort = 47800;
        public const int DiscoveryPort = 47801;

        public const int MinPlayers = 4;
        public const int MaxPlayers = 16;

        public const string SkipVote = "skip";

        public const string DiscoveryMagic = "MAFIA_LAN_V1";
    }

    /// <summary>Validation and normalisation for player names.</summary>
    public static class NameRules
    {
        public const int MinLength = 2;
        public const int MaxLength = 16;

        public static string Clean(string raw)
        {
            string collapsed = Collapse(raw);
            return collapsed.Length > MaxLength ? collapsed.Substring(0, MaxLength).Trim() : collapsed;
        }

        /// <summary>Trims, drops control characters and collapses runs of whitespace without truncating.</summary>
        private static string Collapse(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            var sb = new System.Text.StringBuilder(raw.Length);
            bool lastWasSpace = false;
            foreach (char c in raw.Trim())
            {
                if (char.IsControl(c)) continue;
                if (char.IsWhiteSpace(c))
                {
                    if (!lastWasSpace) sb.Append(' ');
                    lastWasSpace = true;
                }
                else
                {
                    sb.Append(c);
                    lastWasSpace = false;
                }
            }
            return sb.ToString().Trim();
        }

        public static bool IsValid(string raw, out string cleaned, out string error)
        {
            string full = Collapse(raw);
            cleaned = Clean(raw);
            error = null;

            if (full.Length < MinLength)
            {
                error = "Name must be at least " + MinLength + " characters.";
                return false;
            }
            if (full.Length > MaxLength)
            {
                error = "Name must be at most " + MaxLength + " characters.";
                return false;
            }

            foreach (char c in cleaned)
            {
                if (char.IsLetterOrDigit(c) || c == ' ' || c == '_' || c == '-' || c == '.') continue;
                error = "Name can only use letters, numbers, spaces, _, - and .";
                return false;
            }
            return true;
        }

        public static string RandomName(System.Random rng)
        {
            int n = rng != null ? rng.Next(100, 10000) : 1234;
            return "Player" + n;
        }
    }
}
