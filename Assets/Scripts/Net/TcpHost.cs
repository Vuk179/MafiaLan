using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace Mafia.Net
{
    /// <summary>
    /// Threaded TCP server. All network work happens on background threads; the
    /// Unity main thread drains events with <see cref="Drain"/> inside Update.
    /// </summary>
    public sealed class TcpHost
    {
        private const int MaxMessageChars = 256 * 1024;

        private readonly ConcurrentQueue<NetEvent> _events = new ConcurrentQueue<NetEvent>();
        private readonly ConcurrentDictionary<string, ClientConnection> _connections = new ConcurrentDictionary<string, ClientConnection>();

        private TcpListener _listener;
        private Thread _acceptThread;
        private volatile bool _running;
        private int _nextConnectionId;

        public int Port { get; private set; }
        public bool IsRunning => _running;

        public void Start(int port)
        {
            if (_running) throw new InvalidOperationException("Server is already running.");
            try
            {
                _listener = new TcpListener(IPAddress.Any, port);
                _listener.Start(32);
                Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            }
            catch (Exception ex)
            {
                try { _listener?.Stop(); } catch { }
                _listener = null;
                throw new InvalidOperationException("Could not open TCP port " + port + ". " + ex.Message, ex);
            }

            _running = true;
            _acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "MafiaTcpAccept" };
            _acceptThread.Start();
        }

        private void AcceptLoop()
        {
            while (_running)
            {
                TcpClient client;
                try
                {
                    client = _listener.AcceptTcpClient();
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (SocketException)
                {
                    if (!_running) break;
                    Thread.Sleep(25);
                    continue;
                }
                catch (InvalidOperationException)
                {
                    break;
                }

                try
                {
                    client.NoDelay = true;
                }
                catch { }

                string id = "c" + Interlocked.Increment(ref _nextConnectionId);
                ClientConnection connection;
                try
                {
                    connection = new ClientConnection(id, client);
                }
                catch (Exception)
                {
                    try { client.Close(); } catch { }
                    continue;
                }

                _connections[id] = connection;
                _events.Enqueue(NetEvent.Connected(id));

                var readThread = new Thread(() => ReadLoop(connection))
                {
                    IsBackground = true,
                    Name = "MafiaTcpRead-" + id
                };
                readThread.Start();
            }
        }

        private void ReadLoop(ClientConnection connection)
        {
            try
            {
                string line;
                while (_running && (line = connection.Reader.ReadLine()) != null)
                {
                    if (line.Length == 0) continue;
                    if (line.Length > MaxMessageChars)
                    {
                        Drop(connection);
                        return;
                    }

                    Envelope envelope = JsonCodec.ParseEnvelope(line);
                    if (envelope == null) continue;
                    _events.Enqueue(NetEvent.MessageReceived(connection.Id, envelope));
                }
            }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
            catch (SocketException) { }
            catch (Exception) { }

            Drop(connection);
        }

        public bool Send(string connectionId, Envelope envelope)
        {
            if (envelope == null) return false;
            if (!_connections.TryGetValue(connectionId, out ClientConnection connection)) return false;
            return SendRaw(connection, JsonUtility.ToJson(envelope));
        }

        public int Broadcast(Envelope envelope)
        {
            if (envelope == null) return 0;
            string line = JsonUtility.ToJson(envelope);
            int sent = 0;
            foreach (var kv in _connections)
            {
                if (SendRaw(kv.Value, line)) sent++;
            }
            return sent;
        }

        private bool SendRaw(ClientConnection connection, string line)
        {
            try
            {
                lock (connection.WriteLock)
                {
                    connection.Writer.WriteLine(line);
                    connection.Writer.Flush();
                }
                return true;
            }
            catch (Exception)
            {
                Drop(connection);
                return false;
            }
        }

        public void Disconnect(string connectionId)
        {
            if (_connections.TryGetValue(connectionId, out ClientConnection connection)) Drop(connection);
        }

        private void Drop(ClientConnection connection)
        {
            if (!connection.MarkClosed()) return;
            _connections.TryRemove(connection.Id, out _);
            try { connection.Reader?.Dispose(); } catch { }
            try { connection.Writer?.Dispose(); } catch { }
            try { connection.Client.Close(); } catch { }
            _events.Enqueue(NetEvent.Disconnected(connection.Id));
        }

        /// <summary>Returns all events received since the last call. Safe to call from the Unity main thread.</summary>
        public List<NetEvent> Drain()
        {
            var list = new List<NetEvent>();
            while (_events.TryDequeue(out NetEvent evt)) list.Add(evt);
            return list;
        }

        public void Stop()
        {
            if (!_running && _listener == null) return;
            _running = false;
            try { _listener?.Stop(); } catch { }
            _listener = null;

            foreach (var kv in _connections)
            {
                ClientConnection c = kv.Value;
                if (!c.MarkClosed()) continue;
                try { c.Writer?.Dispose(); } catch { }
                try { c.Client.Close(); } catch { }
            }
            _connections.Clear();

            try
            {
                if (_acceptThread != null && _acceptThread.IsAlive) _acceptThread.Join(400);
            }
            catch { }
            _acceptThread = null;
        }

        private sealed class ClientConnection
        {
            private int _closed;

            public string Id { get; }
            public TcpClient Client { get; }
            public StreamReader Reader { get; }
            public StreamWriter Writer { get; }
            public object WriteLock { get; } = new object();

            public ClientConnection(string id, TcpClient client)
            {
                Id = id;
                Client = client;
                NetworkStream stream = client.GetStream();
                Reader = new StreamReader(stream, new UTF8Encoding(false), false, 4096, true);
                Writer = new StreamWriter(stream, new UTF8Encoding(false), 4096, true) { AutoFlush = false, NewLine = "\n" };
            }

            public bool MarkClosed()
            {
                return Interlocked.Exchange(ref _closed, 1) == 0;
            }
        }
    }
}
