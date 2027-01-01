using System;
using Mafia.Core;
using Mafia.Net;
using UnityEngine;

namespace Mafia.App
{
    public enum ClientState
    {
        Idle,
        Connecting,
        Handshaking,
        Connected,
        Closed
    }

    /// <summary>
    /// Client-side session. Dumb terminal: renders server snapshots and forwards
    /// player intents (vote / night action) to the host.
    /// </summary>
    public sealed class ClientSession
    {
        private readonly TcpClientTransport _transport = new TcpClientTransport();
        private float _waitTime;

        public ClientState State { get; private set; } = ClientState.Idle;
        public string PlayerId { get; private set; }
        public string RoomCode { get; private set; }
        public string Username { get; private set; }
        public LobbyStateDto Lobby { get; private set; }
        public GameSnapshot Snapshot { get; private set; }
        public bool IsActive => State != ClientState.Idle && State != ClientState.Closed;

        public event Action<LobbyStateDto> LobbyUpdated;
        public event Action<GameSnapshot> SnapshotUpdated;
        public event Action<string> JoinFailed;
        public event Action<string> RoomClosed;
        public event Action<string> Disconnected;
        public event Action<string> ErrorNotice;

        public void Connect(string host, int port, string username)
        {
            if (State != ClientState.Idle) throw new InvalidOperationException("Session already used.");
            Username = username;
            State = ClientState.Connecting;
            _waitTime = 0f;
            _transport.Connect(host, port);
        }

        public void Tick(float deltaSeconds)
        {
            if (!IsActive) return;

            foreach (NetEvent evt in _transport.Drain())
            {
                if (!IsActive) return;
                HandleEvent(evt);
            }

            if (State == ClientState.Connecting || State == ClientState.Handshaking)
            {
                _waitTime += deltaSeconds;
                float limit = State == ClientState.Connecting ? 7f : 5f;
                if (_waitTime > limit) FailJoin("The host did not respond.");
            }
        }

        private void HandleEvent(NetEvent evt)
        {
            if (evt == null) return;

            switch (evt.Kind)
            {
                case NetEventKind.Connected:
                    if (State != ClientState.Connecting) return;
                    State = ClientState.Handshaking;
                    _waitTime = 0f;
                    // The handshake happens before State becomes Connected, so it uses the
                    // state-free transport send rather than the guarded Send<T> helper.
                    SendRaw(MessageTypes.Hello, new HelloRequest
                    {
                        protocol = GameConstants.ProtocolVersion,
                        username = Username,
                        appVersion = GameConstants.AppVersion
                    });
                    break;

                case NetEventKind.Error:
                    if (State == ClientState.Connecting || State == ClientState.Handshaking)
                    {
                        FailJoin(evt.Error ?? "Could not connect to the host.");
                    }
                    break;

                case NetEventKind.Disconnected:
                    if (State == ClientState.Connected)
                    {
                        string reason = string.IsNullOrEmpty(evt.Error) ? "Connection to the host was lost." : evt.Error;
                        CloseInternal();
                        Disconnected?.Invoke(reason);
                    }
                    else if (State == ClientState.Connecting || State == ClientState.Handshaking)
                    {
                        FailJoin(evt.Error ?? "Could not connect to the host.");
                    }
                    break;

                case NetEventKind.Message:
                    HandleMessage(evt.Message);
                    break;
            }
        }

        private void HandleMessage(Envelope envelope)
        {
            if (envelope == null) return;

            switch (envelope.type)
            {
                case MessageTypes.Welcome:
                {
                    if (State != ClientState.Handshaking) return;
                    var welcome = JsonCodec.Unwrap<WelcomeResponse>(envelope);
                    if (welcome == null || string.IsNullOrEmpty(welcome.playerId))
                    {
                        FailJoin("The host sent an invalid welcome message.");
                        return;
                    }
                    PlayerId = welcome.playerId;
                    RoomCode = welcome.roomCode;
                    State = ClientState.Connected;
                    _waitTime = 0f;
                    break;
                }
                case MessageTypes.Reject:
                {
                    if (State != ClientState.Handshaking) return;
                    var reject = JsonCodec.Unwrap<RejectResponse>(envelope);
                    FailJoin(reject?.reason ?? "The host refused the connection.");
                    break;
                }
                case MessageTypes.Lobby:
                {
                    if (State != ClientState.Connected) return;
                    var lobby = JsonCodec.Unwrap<LobbyStateDto>(envelope);
                    if (lobby == null) return;
                    Lobby = lobby;
                    RoomCode = lobby.roomCode;
                    Snapshot = null;
                    LobbyUpdated?.Invoke(lobby);
                    break;
                }
                case MessageTypes.Snapshot:
                {
                    if (State != ClientState.Connected) return;
                    var snapshot = JsonCodec.Unwrap<GameSnapshot>(envelope);
                    if (snapshot == null) return;
                    snapshot.Normalize();
                    Snapshot = snapshot;
                    SnapshotUpdated?.Invoke(snapshot);
                    break;
                }
                case MessageTypes.Error:
                {
                    var notice = JsonCodec.Unwrap<ErrorNotice>(envelope);
                    if (notice != null && !string.IsNullOrEmpty(notice.message)) ErrorNotice?.Invoke(notice.message);
                    break;
                }
                case MessageTypes.RoomClosed:
                {
                    var notice = JsonCodec.Unwrap<RoomClosedNotice>(envelope);
                    string reason = notice?.reason ?? "The room was closed.";
                    if (!IsActive) return;
                    CloseInternal();
                    RoomClosed?.Invoke(reason);
                    break;
                }
            }
        }

        private void FailJoin(string reason)
        {
            if (!IsActive) return;
            CloseInternal();
            JoinFailed?.Invoke(reason);
        }

        private void CloseInternal()
        {
            State = ClientState.Closed;
            _transport.Close();
        }

        public bool SendVote(string choice)
        {
            return Send(MessageTypes.Vote, new VoteRequest { choice = choice });
        }

        public bool SendNightAction(string[] targets)
        {
            return Send(MessageTypes.NightAction, new NightActionRequest { targets = targets ?? new string[0] });
        }

        public bool SendNightDraft(string[] targets)
        {
            return Send(MessageTypes.NightDraft, new NightDraftRequest { targets = targets ?? new string[0] });
        }

        public bool SendNightNote(string trustId, string distrustId)
        {
            return Send(MessageTypes.NightNote, new NightNoteRequest { trustId = trustId ?? string.Empty, distrustId = distrustId ?? string.Empty });
        }

        public bool SendNoteAdd(bool trust, string targetId)
        {
            return Send(MessageTypes.NoteAdd, new NoteAddRequest { trust = trust, targetId = targetId ?? string.Empty });
        }

        private bool Send<T>(string type, T payload)
        {
            if (State != ClientState.Connected) return false;
            return SendRaw(type, payload);
        }

        private bool SendRaw<T>(string type, T payload)
        {
            if (!_transport.IsConnected) return false;
            return _transport.Send(new Envelope
            {
                type = type,
                data = payload == null ? "{}" : JsonUtility.ToJson(payload)
            });
        }

        /// <summary>Leaves voluntarily. No further events are raised.</summary>
        public void Leave()
        {
            if (!IsActive) return;
            if (State == ClientState.Connected)
            {
                _transport.Send(new Envelope { type = MessageTypes.Leave, data = "{}" });
            }
            CloseInternal();
        }
    }
}
