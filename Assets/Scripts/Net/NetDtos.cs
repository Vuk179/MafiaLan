using System;
using Mafia.Core;

namespace Mafia.Net
{
    public static class MessageTypes
    {
        // Client -> host
        public const string Hello = "hello";
        public const string Vote = "vote";
        public const string NightAction = "night_action";
        public const string NightDraft = "night_draft";
        public const string NightNote = "night_note";
        public const string NoteAdd = "note_add";
        public const string Leave = "leave";

        // Host -> client
        public const string Welcome = "welcome";
        public const string Reject = "reject";
        public const string Lobby = "lobby";
        public const string Snapshot = "snapshot";
        public const string Error = "error";
        public const string RoomClosed = "room_closed";
    }

    /// <summary>Wire envelope. Payloads are JSON strings so new message types need no envelope changes.</summary>
    [Serializable]
    public class Envelope
    {
        public string type;
        public string rid;
        public string data;
    }

    [Serializable]
    public class EmptyPayload
    {
    }

    [Serializable]
    public class HelloRequest
    {
        public string protocol;
        public string username;
        public string appVersion;
    }

    [Serializable]
    public class WelcomeResponse
    {
        public string playerId;
        public string roomCode;
    }

    [Serializable]
    public class RejectResponse
    {
        public string reason;
    }

    [Serializable]
    public class VoteRequest
    {
        public string choice;
    }

    [Serializable]
    public class NightActionRequest
    {
        public string[] targets = new string[0];
    }

    /// <summary>Tentative bad-team pick shown live on the team board (empty list clears it).</summary>
    [Serializable]
    public class NightDraftRequest
    {
        public string[] targets = new string[0];
    }

    /// <summary>Citizen night check-in: who they trust and who they don't (empty = unset).</summary>
    [Serializable]
    public class NightNoteRequest
    {
        public string trustId;
        public string distrustId;
    }

    /// <summary>Notebook note: "I trust" or "I don't trust" one living player.</summary>
    [Serializable]
    public class NoteAddRequest
    {
        public bool trust;
        public string targetId;
    }

    [Serializable]
    public class ErrorNotice
    {
        public string message;
    }

    [Serializable]
    public class RoomClosedNotice
    {
        public string reason;
    }

    [Serializable]
    public class LobbyPlayerDto
    {
        public string id;
        public string name;
        public bool isHost;
        public bool connected;
    }

    [Serializable]
    public class LobbyStateDto
    {
        public string roomCode;
        public string hostIp;
        public int tcpPort;
        public string hostName;
        public LobbyPlayerDto[] players = new LobbyPlayerDto[0];
        public GameSettings settings = new GameSettings();
        public int minPlayers;
        public int maxPlayers;
        public int maxMafia;
        public bool canStart;
        public string startBlockedReason;
    }

    // ------------------------------------------------------------------
    // UDP discovery
    // ------------------------------------------------------------------

    [Serializable]
    public class DiscoveryPacket
    {
        public string magic;
        public string kind; // "query" or "announce"
        public string protocol;
        public string roomCode;
        public string hostName;
        public int tcpPort;
        public int players;
        public int maxPlayers;
    }

    public sealed class DiscoveryInfo
    {
        public string RoomCode;
        public string HostName;
        public int TcpPort;
        public int Players;
        public int MaxPlayers;
    }

    public sealed class DiscoveredRoom
    {
        public string Address;
        public int TcpPort;
        public string RoomCode;
        public string HostName;
        public int Players;
        public int MaxPlayers;
        public DateTime LastSeenUtc;

        // One room can answer on several local addresses (LAN IP, loopback, second NIC);
        // dedupe by the room itself so the list never shows the same lobby twice.
        public string Key => RoomCode + ":" + TcpPort;
    }

    // ------------------------------------------------------------------
    // Transport events
    // ------------------------------------------------------------------

    public enum NetEventKind
    {
        Connected,
        Message,
        Disconnected,
        Error
    }

    public sealed class NetEvent
    {
        public NetEventKind Kind;
        public string ConnectionId;
        public Envelope Message;
        public string Error;

        public static NetEvent Connected(string connectionId)
        {
            return new NetEvent { Kind = NetEventKind.Connected, ConnectionId = connectionId };
        }

        public static NetEvent MessageReceived(string connectionId, Envelope message)
        {
            return new NetEvent { Kind = NetEventKind.Message, ConnectionId = connectionId, Message = message };
        }

        public static NetEvent Disconnected(string connectionId, string reason = null)
        {
            return new NetEvent { Kind = NetEventKind.Disconnected, ConnectionId = connectionId, Error = reason };
        }

        public static NetEvent Failed(string connectionId, string error)
        {
            return new NetEvent { Kind = NetEventKind.Error, ConnectionId = connectionId, Error = error };
        }
    }
}
