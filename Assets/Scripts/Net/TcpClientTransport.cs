using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace Mafia.Net
{
    /// <summary>
    /// Threaded TCP client transport. Connection, reading and writing never block
    /// the Unity main thread; polling <see cref="Drain"/> returns queued events.
    /// </summary>
    public sealed class TcpClientTransport
    {
        private const int MaxMessageChars = 256 * 1024;

        private readonly ConcurrentQueue<NetEvent> _events = new ConcurrentQueue<NetEvent>();
        private readonly object _writeLock = new object();

        private TcpClient _client;
        private StreamReader _reader;
        private StreamWriter _writer;
        private Thread _thread;
        private volatile bool _running;
        private volatile bool _closing;
        private volatile bool _isConnected;

        public bool IsConnected => _isConnected;

        public void Connect(string host, int port, int timeoutMs = 4000)
        {
            if (_running) throw new InvalidOperationException("Already connecting or connected.");
            _running = true;
            _closing = false;
            _isConnected = false;
            _thread = new Thread(() => ConnectLoop(host, port, timeoutMs))
            {
                IsBackground = true,
                Name = "MafiaTcpClient"
            };
            _thread.Start();
        }

        private void ConnectLoop(string host, int port, int timeoutMs)
        {
            bool connected = false;
            bool errorReported = false;

            try
            {
                var client = new TcpClient(AddressFamily.InterNetwork);
                var task = client.ConnectAsync(host, port);
                bool finished;
                try
                {
                    finished = task.Wait(timeoutMs);
                }
                catch (AggregateException)
                {
                    finished = true; // faulted: reported below
                }

                if (!finished)
                {
                    try { client.Close(); } catch { }
                    if (!_closing) _events.Enqueue(NetEvent.Failed("server", "Connection timed out. Is the host on the same Wi-Fi?"));
                    errorReported = true;
                    return;
                }

                task.GetAwaiter().GetResult(); // throws the real socket exception on failure
                client.NoDelay = true;

                NetworkStream stream = client.GetStream();
                _client = client;
                _reader = new StreamReader(stream, new UTF8Encoding(false), false, 4096, true);
                _writer = new StreamWriter(stream, new UTF8Encoding(false), 4096, true) { AutoFlush = false, NewLine = "\n" };
                connected = true;
                _isConnected = true;
                _events.Enqueue(NetEvent.Connected("server"));

                string line;
                while (_running && !_closing && (line = _reader.ReadLine()) != null)
                {
                    if (line.Length == 0) continue;
                    if (line.Length > MaxMessageChars) break;
                    Envelope envelope = JsonCodec.ParseEnvelope(line);
                    if (envelope == null) continue;
                    _events.Enqueue(NetEvent.MessageReceived("server", envelope));
                }
            }
            catch (Exception ex)
            {
                if (!_closing && !connected)
                {
                    _events.Enqueue(NetEvent.Failed("server", FriendlyError(ex)));
                    errorReported = true;
                }
            }
            finally
            {
                CloseInternal();
                if (!_closing)
                {
                    if (connected) _events.Enqueue(NetEvent.Disconnected("server", "Connection to the host was lost."));
                    else if (!errorReported) _events.Enqueue(NetEvent.Failed("server", "Could not connect to the host."));
                }
            }
        }

        private static string FriendlyError(Exception ex)
        {
            if (ex is AggregateException agg && agg.InnerException != null) ex = agg.InnerException;
            if (ex is TimeoutException) return "Connection timed out. Is the host on the same Wi-Fi?";
            if (ex is SocketException se)
            {
                switch (se.SocketErrorCode)
                {
                    case SocketError.ConnectionRefused:
                        return "The host refused the connection. Is the room still open?";
                    case SocketError.HostNotFound:
                    case SocketError.NoData:
                    case SocketError.TryAgain:
                        return "Host not found. Check the IP address.";
                    case SocketError.TimedOut:
                        return "Connection timed out. Is the host on the same Wi-Fi?";
                    case SocketError.NetworkUnreachable:
                    case SocketError.HostUnreachable:
                    case SocketError.NetworkDown:
                        return "Host is unreachable. Make sure both devices are on the same Wi-Fi.";
                    case SocketError.ConnectionReset:
                        return "The connection was reset by the host.";
                    default:
                        return "Could not connect: " + se.Message;
                }
            }
            return "Could not connect to the host.";
        }

        public bool Send(Envelope envelope)
        {
            if (envelope == null || !_isConnected) return false;
            StreamWriter writer = _writer;
            if (writer == null) return false;
            try
            {
                string line = JsonUtility.ToJson(envelope);
                lock (_writeLock)
                {
                    writer.WriteLine(line);
                    writer.Flush();
                }
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public List<NetEvent> Drain()
        {
            var list = new List<NetEvent>();
            while (_events.TryDequeue(out NetEvent evt)) list.Add(evt);
            return list;
        }

        /// <summary>Closes the socket immediately and suppresses further callbacks.</summary>
        public void Close()
        {
            _closing = true;
            _running = false;
            CloseInternal();
        }

        private void CloseInternal()
        {
            _isConnected = false;
            try { _writer?.Dispose(); } catch { }
            try { _reader?.Dispose(); } catch { }
            try { _client?.Close(); } catch { }
            _writer = null;
            _reader = null;
            _client = null;
        }
    }
}
