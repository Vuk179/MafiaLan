using System;
using System.Collections.Generic;
using System.Linq;
using Mafia.Core;
using Mafia.Net;
using UnityEngine;

namespace Mafia.App
{
    /// <summary>
    /// The host's live session: owns the authoritative <see cref="MafiaGame"/>,
    /// the LAN server, room discovery and all connected players.
    /// All public methods must be called from the Unity main thread.
    /// </summary>
    public sealed class HostSession
    {
        private const string RoomCodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

        private readonly TcpHost _transport = new TcpHost();
        private readonly MafiaGame _game = new MafiaGame();
        private readonly List<LobbyPlayerDto> _lobby = new List<LobbyPlayerDto>();
        private readonly Dictionary<string, string> _connToPlayer = new Dictionary<string, string>();
        private readonly Dictionary<string, string> _playerToConn = new Dictionary<string, string>();
        private readonly GameSettings _settings = new GameSettings();
        private readonly int _tcpPort;
        private readonly int _discoveryPort;

        private LanDiscoveryResponder _discovery;
        private string _roomCode;
        private string _hostIp;
        private string _hostName;
        private string _hostPlayerId;
        private GameSnapshot _hostSnapshot;
        private bool _started;
        private volatile int _lobbyPlayerCount;

        public string PlayerId => _hostPlayerId;
        public string RoomCode => _roomCode;
        public string HostIp => _hostIp;
        public int TcpPort => _transport.Port;
        public string HostName => _hostName;
        public bool InGame => _game.Phase != GamePhase.Lobby;
        public GamePhase Phase => _game.Phase;
        public GameSnapshot HostSnapshot => _hostSnapshot;
        public bool IsRunning => _started;

        public event Action<LobbyStateDto> LobbyUpdated;
        public event Action<GameSnapshot> SnapshotUpdated;

        /// <summary>tcpPort/discoveryPort are injectable for tests (use 0 for an ephemeral TCP port and no discovery).</summary>
        public HostSession(int tcpPort = GameConstants.TcpPort, int discoveryPort = GameConstants.DiscoveryPort)
        {
            _tcpPort = tcpPort;
            _discoveryPort = discoveryPort;
            _settings.Clamp();
        }

        public bool Start(string hostName, out string error)
        {
            error = null;
            if (_started) { error = "Session is already running."; return false; }
            if (!NameRules.IsValid(hostName, out string cleaned, out string nameError))
            {
                error = nameError;
                return false;
            }

            try
            {
                _transport.Start(_tcpPort);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }

            _hostName = cleaned;
            _hostPlayerId = NewPlayerId();
            _roomCode = GenerateRoomCode();
            _hostIp = NetUtil.GetBestLocalIPv4();
            _lobby.Clear();
            _connToPlayer.Clear();
            _playerToConn.Clear();
            _lobby.Add(new LobbyPlayerDto { id = _hostPlayerId, name = _hostName, isHost = true, connected = true });
            _lobbyPlayerCount = 1;
            _settings.Clamp();
            _settings.MafiaCount = GameSettings.ClampMafiaCount(_settings.MafiaCount, _lobby.Count);
            _hostSnapshot = null;

            if (_discoveryPort > 0)
            {
                try
                {
                    _discovery = new LanDiscoveryResponder(_discoveryPort, BuildDiscoveryInfo);
                    _discovery.Start();
                }
                catch (Exception)
                {
                    // Auto-discovery is best effort; direct IP join still works.
                    _discovery = null;
                }
            }

            _started = true;
            BroadcastLobby();
            return true;
        }

        private DiscoveryInfo BuildDiscoveryInfo()
        {
            return new DiscoveryInfo
            {
                RoomCode = _roomCode,
                HostName = _hostName,
                TcpPort = _transport.Port,
                Players = _lobbyPlayerCount,
                MaxPlayers = GameConstants.MaxPlayers
            };
        }

        public void Tick(float deltaSeconds)
        {
            if (!_started) return;

            foreach (NetEvent evt in _transport.Drain())
            {
                if (!_started) break;
                HandleNetEvent(evt);
            }
        }

        // ------------------------------------------------------------------
        // Lobby
        // ------------------------------------------------------------------

        public LobbyStateDto BuildLobbyState()
        {
            string blocked = _settings.ValidateFor(_lobby.Count);
            return new LobbyStateDto
            {
                roomCode = _roomCode,
                hostIp = _hostIp,
                tcpPort = _transport.Port,
                hostName = _hostName,
                players = _lobby.Select(p => new LobbyPlayerDto
                {
                    id = p.id,
                    name = p.name,
                    isHost = p.isHost,
                    connected = p.connected
                }).ToArray(),
                settings = _settings.Clone(),
                minPlayers = GameConstants.MinPlayers,
                maxPlayers = GameConstants.MaxPlayers,
                maxMafia = GameSettings.MaxMafiaFor(_lobby.Count),
                canStart = blocked == null,
                startBlockedReason = blocked
            };
        }

        private void BroadcastLobby()
        {
            if (!_started) return;
            LobbyStateDto state = BuildLobbyState();
            Envelope envelope = MakeEnvelope(MessageTypes.Lobby, state);
            foreach (var kv in _playerToConn)
            {
                _transport.Send(kv.Value, envelope);
            }
            LobbyUpdated?.Invoke(state);
        }

        public bool UpdateSettings(GameSettings settings, out string error)
        {
            error = null;
            if (!_started) { error = "Session is not running."; return false; }
            if (settings == null) { error = "Missing settings."; return false; }
            if (InGame) { error = "Settings can only be changed in the lobby."; return false; }

            GameSettings copy = settings.Clone();
            copy.Clamp();
            copy.MafiaCount = GameSettings.ClampMafiaCount(copy.MafiaCount, _lobby.Count);

            _settings.MafiaCount = copy.MafiaCount;
            _settings.IncludeDetective = copy.IncludeDetective;
            _settings.IncludeDoctor = copy.IncludeDoctor;
            _settings.IncludeJournalist = copy.IncludeJournalist;
            _settings.IncludeLady = copy.IncludeLady;
            _settings.RevealEliminatedRoles = copy.RevealEliminatedRoles;
            BroadcastLobby();
            return true;
        }

        public bool StartGame(out string error)
        {
            error = null;
            if (!_started) { error = "Session is not running."; return false; }
            if (InGame) { error = "A game is already running."; return false; }

            _settings.Clamp();
            _settings.MafiaCount = GameSettings.ClampMafiaCount(_settings.MafiaCount, _lobby.Count);
            error = _settings.ValidateFor(_lobby.Count);
            if (error != null) return false;

            var states = _lobby.Select(p => new PlayerState
            {
                Id = p.id,
                Name = p.name,
                IsHost = p.isHost,
                IsConnected = true
            }).ToList();

            try
            {
                _game.StartGame(_settings, states);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }

            _discovery?.SetPaused(true);
            BroadcastSnapshots();
            return true;
        }

        public bool KickPlayer(string playerId, out string error)
        {
            error = null;
            if (!_started) { error = "Session is not running."; return false; }
            if (InGame) { error = "Players can only be removed in the lobby."; return false; }
            if (string.IsNullOrEmpty(playerId) || playerId == _hostPlayerId) { error = "You cannot remove yourself."; return false; }
            if (!_playerToConn.TryGetValue(playerId, out string connId)) { error = "Player is no longer in the room."; return false; }

            _playerToConn.Remove(playerId);
            _connToPlayer.Remove(connId);
            _lobby.RemoveAll(p => p.id == playerId);
            _lobbyPlayerCount = _lobby.Count;
            _settings.MafiaCount = GameSettings.ClampMafiaCount(_settings.MafiaCount, _lobby.Count);

            Envelope closed = MakeEnvelope(MessageTypes.RoomClosed, new RoomClosedNotice { reason = "You were removed from the room." });
            _transport.Send(connId, closed);
            _transport.Disconnect(connId);
            BroadcastLobby();
            return true;
        }

        // ------------------------------------------------------------------
        // Gameplay
        // ------------------------------------------------------------------

        private void PushSnapshot(PlayerState player)
        {
            if (!_started || player == null) return;

            if (player.IsHost)
            {
                _hostSnapshot = _game.BuildSnapshot(player.Id);
                SnapshotUpdated?.Invoke(_hostSnapshot);
            }
            else if (player.IsConnected && _playerToConn.TryGetValue(player.Id, out string connId))
            {
                Envelope envelope = MakeEnvelope(MessageTypes.Snapshot, _game.BuildSnapshot(player.Id));
                _transport.Send(connId, envelope);
            }
        }

        private void BroadcastSnapshots()
        {
            if (!_started || _game.Phase == GamePhase.Lobby) return;

            foreach (PlayerState player in _game.Players) PushSnapshot(player);
        }

        /// <summary>
        /// Refreshes only the living, connected bad-team members. Used for tentative picks so
        /// the town's phones are neither interrupted nor told that a draft changed.
        /// </summary>
        private void BroadcastTeamBoard()
        {
            if (!_started || _game.Phase != GamePhase.Night) return;

            foreach (PlayerState player in _game.Players)
            {
                if (!player.IsAlive || !player.IsConnected || player.Role.Team != Team.Mafia) continue;
                PushSnapshot(player);
            }
        }

        public bool SubmitVote(string choice, out string error)
        {
            error = null;
            if (!_started) { error = "Session is not running."; return false; }
            if (!_game.SubmitVote(_hostPlayerId, choice, out error)) return false;
            BroadcastSnapshots();
            return true;
        }

        public bool SubmitNightAction(string[] targets, out string error)
        {
            error = null;
            if (!_started) { error = "Session is not running."; return false; }
            if (!_game.SubmitNightAction(_hostPlayerId, targets, out error)) return false;
            BroadcastSnapshots();
            return true;
        }

        public bool SubmitNightDraft(string[] targets, out string error)
        {
            error = null;
            if (!_started) { error = "Session is not running."; return false; }
            if (!_game.SubmitNightDraft(_hostPlayerId, targets, out error)) return false;
            BroadcastTeamBoard();
            return true;
        }

        public bool SubmitNightNote(string trustId, string distrustId, out string error)
        {
            error = null;
            if (!_started) { error = "Session is not running."; return false; }
            if (!_game.SubmitNightNote(_hostPlayerId, trustId, distrustId, out error)) return false;
            PushSnapshot(_game.GetPlayer(_hostPlayerId));
            return true;
        }

        public bool SubmitNoteAdd(bool trust, string targetId, out string error)
        {
            error = null;
            if (!_started) { error = "Session is not running."; return false; }
            if (!_game.AddNotebookNote(_hostPlayerId, trust, targetId, out error)) return false;
            PushSnapshot(_game.GetPlayer(_hostPlayerId));
            return true;
        }

        public bool EndDay(out string error)
        {
            error = null;
            if (!_started) { error = "Session is not running."; return false; }
            if (!_game.HostEndDay(out error)) return false;
            BroadcastSnapshots();
            return true;
        }

        /// <summary>After game over: keeps connected players, drops the dead match and reopens the room.</summary>
        public bool ReturnToLobby(out string error)
        {
            error = null;
            if (!_started) { error = "Session is not running."; return false; }
            if (_game.Phase != GamePhase.GameOver) { error = "The game is not over yet."; return false; }

            var returning = new List<LobbyPlayerDto>();
            foreach (PlayerState player in _game.Players)
            {
                if (!player.IsConnected) continue;
                returning.Add(new LobbyPlayerDto
                {
                    id = player.Id,
                    name = player.Name,
                    isHost = player.IsHost,
                    connected = true
                });
            }
            if (returning.All(p => !p.isHost))
            {
                returning.Insert(0, new LobbyPlayerDto { id = _hostPlayerId, name = _hostName, isHost = true, connected = true });
            }

            _lobby.Clear();
            _lobby.AddRange(returning);
            _lobbyPlayerCount = _lobby.Count;

            _game.ResetToLobby();
            _hostSnapshot = null;
            _settings.MafiaCount = GameSettings.ClampMafiaCount(_settings.MafiaCount, _lobby.Count);
            _discovery?.SetPaused(false);
            BroadcastLobby();
            return true;
        }

        // ------------------------------------------------------------------
        // Network events
        // ------------------------------------------------------------------

        private void HandleNetEvent(NetEvent evt)
        {
            if (evt == null) return;
            switch (evt.Kind)
            {
                case NetEventKind.Message:
                    HandleMessage(evt.ConnectionId, evt.Message);
                    break;
                case NetEventKind.Disconnected:
                    HandleDisconnected(evt.ConnectionId);
                    break;
                case NetEventKind.Connected:
                case NetEventKind.Error:
                default:
                    break;
            }
        }

        private void HandleMessage(string connId, Envelope envelope)
        {
            if (envelope == null) return;

            if (!_connToPlayer.TryGetValue(connId, out string playerId))
            {
                if (envelope.type == MessageTypes.Hello) HandleHello(connId, envelope);
                return;
            }

            switch (envelope.type)
            {
                case MessageTypes.Vote:
                {
                    var request = JsonCodec.Unwrap<VoteRequest>(envelope);
                    if (request == null) return;
                    if (_game.SubmitVote(playerId, request.choice, out string error))
                    {
                        BroadcastSnapshots();
                    }
                    else
                    {
                        SendError(connId, error);
                    }
                    break;
                }
                case MessageTypes.NightAction:
                {
                    var request = JsonCodec.Unwrap<NightActionRequest>(envelope);
                    if (request == null) return;
                    if (_game.SubmitNightAction(playerId, request.targets ?? new string[0], out string error))
                    {
                        BroadcastSnapshots();
                    }
                    else
                    {
                        SendError(connId, error);
                    }
                    break;
                }
                case MessageTypes.NightDraft:
                {
                    var request = JsonCodec.Unwrap<NightDraftRequest>(envelope);
                    if (request == null) return;
                    // Drafts are best-effort and often race with dawn; invalid ones are dropped quietly.
                    if (_game.SubmitNightDraft(playerId, request.targets ?? new string[0], out _))
                    {
                        BroadcastTeamBoard();
                    }
                    break;
                }
                case MessageTypes.NightNote:
                {
                    var request = JsonCodec.Unwrap<NightNoteRequest>(envelope);
                    if (request == null) return;
                    if (_game.SubmitNightNote(playerId, request.trustId, request.distrustId, out string error))
                    {
                        PushSnapshot(_game.GetPlayer(playerId));
                    }
                    else if (_game.Phase == GamePhase.Night)
                    {
                        SendError(connId, error);
                    }
                    break;
                }
                case MessageTypes.NoteAdd:
                {
                    var request = JsonCodec.Unwrap<NoteAddRequest>(envelope);
                    if (request == null) return;
                    if (_game.AddNotebookNote(playerId, request.trust, request.targetId, out string error))
                    {
                        PushSnapshot(_game.GetPlayer(playerId));
                    }
                    else
                    {
                        SendError(connId, error);
                    }
                    break;
                }
                case MessageTypes.Leave:
                    RemoveMappedPlayer(connId, playerId);
                    _transport.Disconnect(connId);
                    break;
            }
        }

        private void HandleHello(string connId, Envelope envelope)
        {
            var request = JsonCodec.Unwrap<HelloRequest>(envelope);
            string rejectReason = null;
            string cleanedName = null;

            if (request == null)
            {
                rejectReason = "Invalid join request.";
            }
            else if (request.protocol != GameConstants.ProtocolVersion)
            {
                rejectReason = "This app version is not compatible with the host.";
            }
            else if (!NameRules.IsValid(request.username, out cleanedName, out string nameError))
            {
                rejectReason = nameError;
            }
            else if (InGame)
            {
                rejectReason = "A game is already in progress. Wait for the next round.";
            }
            else if (_lobby.Count >= GameConstants.MaxPlayers)
            {
                rejectReason = "The room is full.";
            }
            else if (_lobby.Any(p => string.Equals(p.name, cleanedName, StringComparison.OrdinalIgnoreCase)))
            {
                rejectReason = "That name is already taken in this room.";
            }

            if (rejectReason != null)
            {
                _transport.Send(connId, MakeEnvelope(MessageTypes.Reject, new RejectResponse { reason = rejectReason }));
                _transport.Disconnect(connId);
                return;
            }

            string playerId = NewPlayerId();
            _lobby.Add(new LobbyPlayerDto { id = playerId, name = cleanedName, isHost = false, connected = true });
            _lobbyPlayerCount = _lobby.Count;
            _connToPlayer[connId] = playerId;
            _playerToConn[playerId] = connId;

            _transport.Send(connId, MakeEnvelope(MessageTypes.Welcome, new WelcomeResponse { playerId = playerId, roomCode = _roomCode }));
            BroadcastLobby();
        }

        private void HandleDisconnected(string connId)
        {
            if (!_connToPlayer.TryGetValue(connId, out string playerId)) return;
            RemoveMappedPlayer(connId, playerId);
        }

        private void RemoveMappedPlayer(string connId, string playerId)
        {
            _connToPlayer.Remove(connId);
            _playerToConn.Remove(playerId);

            if (!InGame)
            {
                _lobby.RemoveAll(p => p.id == playerId);
                _lobbyPlayerCount = _lobby.Count;
                _settings.MafiaCount = GameSettings.ClampMafiaCount(_settings.MafiaCount, _lobby.Count);
                BroadcastLobby();
            }
            else
            {
                _game.SetConnected(playerId, false);
                BroadcastSnapshots();
            }
        }

        private void SendError(string connId, string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            _transport.Send(connId, MakeEnvelope(MessageTypes.Error, new ErrorNotice { message = message }));
        }

        // ------------------------------------------------------------------
        // Shutdown
        // ------------------------------------------------------------------

        public void Close()
        {
            if (!_started) return;

            Envelope closed = MakeEnvelope(MessageTypes.RoomClosed, new RoomClosedNotice { reason = "The host closed the room." });
            foreach (var kv in _playerToConn)
            {
                _transport.Send(kv.Value, closed);
            }

            _transport.Stop();
            _discovery?.Stop();
            _discovery = null;

            _started = false;
            _lobby.Clear();
            _lobbyPlayerCount = 0;
            _connToPlayer.Clear();
            _playerToConn.Clear();
            _hostSnapshot = null;
            _game.ResetToLobby();
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------

        private static Envelope MakeEnvelope<T>(string type, T payload)
        {
            return new Envelope
            {
                type = type,
                data = payload == null ? "{}" : JsonUtility.ToJson(payload)
            };
        }

        private string NewPlayerId()
        {
            string id;
            do
            {
                id = "p" + Guid.NewGuid().ToString("N").Substring(0, 8);
            } while (_lobby.Any(p => p.id == id) || id == _hostPlayerId);
            return id;
        }

        private static string GenerateRoomCode()
        {
            var rng = new System.Random(Guid.NewGuid().GetHashCode());
            var chars = new char[6];
            for (int i = 0; i < chars.Length; i++) chars[i] = RoomCodeAlphabet[rng.Next(RoomCodeAlphabet.Length)];
            return new string(chars);
        }
    }
}
