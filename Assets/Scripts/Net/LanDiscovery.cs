using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Mafia.Core;
using UnityEngine;

namespace Mafia.Net
{
    /// <summary>
    /// Answers UDP broadcast discovery queries from clients on the same network.
    /// Runs on a background thread.
    /// </summary>
    public sealed class LanDiscoveryResponder
    {
        private readonly int _port;
        private readonly Func<DiscoveryInfo> _infoProvider;
        private UdpClient _udp;
        private Thread _thread;
        private volatile bool _running;
        private volatile bool _paused;

        public LanDiscoveryResponder(int port, Func<DiscoveryInfo> infoProvider)
        {
            _port = port;
            _infoProvider = infoProvider;
        }

        public void Start()
        {
            if (_running) return;
            try
            {
                _udp = new UdpClient(AddressFamily.InterNetwork);
                _udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                _udp.Client.EnableBroadcast = true;
                _udp.Client.Bind(new IPEndPoint(IPAddress.Any, _port));
            }
            catch (Exception ex)
            {
                try { _udp?.Close(); } catch { }
                _udp = null;
                throw new InvalidOperationException("Could not open UDP discovery port " + _port + ".", ex);
            }

            _running = true;
            _thread = new Thread(ReceiveLoop) { IsBackground = true, Name = "MafiaDiscoveryResponder" };
            _thread.Start();
        }

        public void SetPaused(bool paused)
        {
            _paused = paused;
        }

        private void ReceiveLoop()
        {
            var remote = new IPEndPoint(IPAddress.Any, 0);
            while (_running)
            {
                try
                {
                    byte[] data = _udp.Receive(ref remote);
                    if (_paused || data == null || data.Length == 0) continue;

                    DiscoveryPacket query = null;
                    try { query = JsonUtility.FromJson<DiscoveryPacket>(Encoding.UTF8.GetString(data)); }
                    catch { }
                    if (query == null || query.magic != GameConstants.DiscoveryMagic || query.kind != "query") continue;

                    DiscoveryInfo info = _infoProvider?.Invoke();
                    if (info == null) continue;

                    var reply = new DiscoveryPacket
                    {
                        magic = GameConstants.DiscoveryMagic,
                        kind = "announce",
                        protocol = GameConstants.ProtocolVersion,
                        roomCode = info.RoomCode,
                        hostName = info.HostName,
                        tcpPort = info.TcpPort,
                        players = info.Players,
                        maxPlayers = info.MaxPlayers
                    };
                    byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(reply));
                    try { _udp.Send(bytes, bytes.Length, remote); }
                    catch (SocketException) { }
                    catch (ObjectDisposedException) { if (!_running) break; }
                }
                catch (SocketException)
                {
                    if (!_running) break;
                    // Windows reports ICMP port-unreachable from an earlier reply as
                    // ConnectionReset on the next Receive; just keep listening.
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception)
                {
                    if (!_running) break;
                }
            }
        }

        public void Stop()
        {
            if (!_running && _udp == null) return;
            _running = false;
            try { _udp?.Close(); } catch { }
            _udp = null;
            try
            {
                if (_thread != null && _thread.IsAlive) _thread.Join(400);
            }
            catch { }
            _thread = null;
        }
    }

    /// <summary>
    /// Broadcasts discovery queries and collects room announcements. Results are
    /// thread-safe and expire automatically if a host stops responding.
    /// </summary>
    public sealed class LanDiscoveryBrowser
    {
        private const float RoomTtlSeconds = 4.5f;

        private readonly int _port;
        private readonly object _roomsLock = new object();
        private readonly Dictionary<string, DiscoveredRoom> _rooms = new Dictionary<string, DiscoveredRoom>();
        private UdpClient _udp;
        private Thread _receiveThread;
        private Thread _broadcastThread;
        private volatile bool _running;

        public LanDiscoveryBrowser(int port)
        {
            _port = port;
        }

        public void Start()
        {
            if (_running) return;
            _udp = new UdpClient(AddressFamily.InterNetwork);
            _udp.Client.EnableBroadcast = true;
            _udp.Client.Bind(new IPEndPoint(IPAddress.Any, 0));
            DisableUdpConnectionReset(_udp.Client);

            _running = true;
            _receiveThread = new Thread(ReceiveLoop) { IsBackground = true, Name = "MafiaDiscoveryBrowserRx" };
            _broadcastThread = new Thread(BroadcastLoop) { IsBackground = true, Name = "MafiaDiscoveryBrowserTx" };
            _receiveThread.Start();
            _broadcastThread.Start();
        }

        internal static void DisableUdpConnectionReset(Socket socket)
        {
            // On Windows, an ICMP "port unreachable" from a dead peer can make the
            // next Receive throw ConnectionReset. Disable that behaviour if available.
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            try
            {
                const int SIO_UDP_CONNRESET = -1744830452;
                socket.IOControl(SIO_UDP_CONNRESET, new byte[] { 0 }, null);
            }
            catch { }
        }

        private void BroadcastLoop()
        {
            while (_running)
            {
                SendQuery();
                for (int i = 0; i < 12 && _running; i++) Thread.Sleep(100);
            }
        }

        private void SendQuery()
        {
            try
            {
                var query = new DiscoveryPacket
                {
                    magic = GameConstants.DiscoveryMagic,
                    kind = "query",
                    protocol = GameConstants.ProtocolVersion
                };
                byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(query));
                var targets = NetUtil.GetBroadcastTargets();
                foreach (string target in targets)
                {
                    if (!_running) break;
                    try
                    {
                        var endpoint = new IPEndPoint(IPAddress.Parse(target), _port);
                        _udp.Send(bytes, bytes.Length, endpoint);
                    }
                    catch (SocketException) { }
                    catch (ObjectDisposedException) { return; }
                    catch (ArgumentException) { }
                }
            }
            catch (ObjectDisposedException) { }
            catch (Exception) { }
        }

        private void ReceiveLoop()
        {
            var remote = new IPEndPoint(IPAddress.Any, 0);
            while (_running)
            {
                try
                {
                    byte[] data = _udp.Receive(ref remote);
                    if (data == null || data.Length == 0) continue;

                    DiscoveryPacket packet = null;
                    try { packet = JsonUtility.FromJson<DiscoveryPacket>(Encoding.UTF8.GetString(data)); }
                    catch { }
                    if (packet == null || packet.magic != GameConstants.DiscoveryMagic || packet.kind != "announce") continue;
                    if (packet.protocol != GameConstants.ProtocolVersion) continue;
                    if (packet.tcpPort <= 0 || string.IsNullOrEmpty(packet.roomCode)) continue;

                    var room = new DiscoveredRoom
                    {
                        Address = remote.Address.ToString(),
                        TcpPort = packet.tcpPort,
                        RoomCode = packet.roomCode,
                        HostName = string.IsNullOrEmpty(packet.hostName) ? "Host" : packet.hostName,
                        Players = packet.players,
                        MaxPlayers = packet.maxPlayers > 0 ? packet.maxPlayers : GameConstants.MaxPlayers,
                        LastSeenUtc = DateTime.UtcNow
                    };

                    lock (_roomsLock)
                    {
                        _rooms[room.Key] = room;
                    }
                }
                catch (SocketException)
                {
                    if (!_running) break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception)
                {
                    if (!_running) break;
                }
            }
        }

        public List<DiscoveredRoom> GetRooms()
        {
            var result = new List<DiscoveredRoom>();
            DateTime now = DateTime.UtcNow;
            lock (_roomsLock)
            {
                var expired = new List<string>();
                foreach (var kv in _rooms)
                {
                    if ((now - kv.Value.LastSeenUtc).TotalSeconds > RoomTtlSeconds) expired.Add(kv.Key);
                    else result.Add(kv.Value);
                }
                foreach (string key in expired) _rooms.Remove(key);
            }
            result.Sort((a, b) =>
            {
                int cmp = string.Compare(a.HostName, b.HostName, StringComparison.OrdinalIgnoreCase);
                return cmp != 0 ? cmp : string.Compare(a.RoomCode, b.RoomCode, StringComparison.Ordinal);
            });
            return result;
        }

        public void Stop()
        {
            if (!_running && _udp == null) return;
            _running = false;
            try { _udp?.Close(); } catch { }
            _udp = null;
            try { if (_receiveThread != null && _receiveThread.IsAlive) _receiveThread.Join(300); } catch { }
            try { if (_broadcastThread != null && _broadcastThread.IsAlive) _broadcastThread.Join(300); } catch { }
            _receiveThread = null;
            _broadcastThread = null;
            lock (_roomsLock) _rooms.Clear();
        }
    }

    public static class NetUtil
    {
        /// <summary>All broadcast addresses for active IPv4 interfaces, plus global broadcast and loopback.</summary>
        public static List<string> GetBroadcastTargets()
        {
            var targets = new List<string> { "255.255.255.255", "127.0.0.1" };

            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                    foreach (UnicastIPAddressInformation ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        if (ua.IPv4Mask == null) continue;

                        byte[] address = ua.Address.GetAddressBytes();
                        byte[] mask = ua.IPv4Mask.GetAddressBytes();
                        if (address.Length != 4 || mask.Length != 4) continue;

                        byte[] broadcast = new byte[4];
                        for (int i = 0; i < 4; i++) broadcast[i] = (byte)(address[i] | ~mask[i]);
                        string value = new IPAddress(broadcast).ToString();
                        if (!targets.Contains(value)) targets.Add(value);
                    }
                }
            }
            catch { }

            return targets;
        }

        public static List<string> GetLocalIPv4Addresses()
        {
            var result = new List<string>();
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                    foreach (UnicastIPAddressInformation ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        string value = ua.Address.ToString();
                        if (!result.Contains(value)) result.Add(value);
                    }
                }
            }
            catch { }
            return result;
        }

        public static string GetBestLocalIPv4()
        {
            List<string> addresses = GetLocalIPv4Addresses();
            foreach (string address in addresses)
            {
                if (address.StartsWith("192.168.", StringComparison.Ordinal) ||
                    address.StartsWith("10.", StringComparison.Ordinal) ||
                    IsPrivate172(address))
                {
                    return address;
                }
            }
            foreach (string address in addresses)
            {
                if (!address.StartsWith("169.254.", StringComparison.Ordinal)) return address;
            }
            return addresses.Count > 0 ? addresses[0] : "127.0.0.1";
        }

        private static bool IsPrivate172(string address)
        {
            if (!address.StartsWith("172.", StringComparison.Ordinal)) return false;
            string[] parts = address.Split('.');
            if (parts.Length != 4) return false;
            return int.TryParse(parts[1], out int second) && second >= 16 && second <= 31;
        }

        public static bool IsValidIPv4(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            string[] parts = value.Trim().Split('.');
            if (parts.Length != 4) return false;
            foreach (string part in parts)
            {
                if (part.Length == 0 || part.Length > 3) return false;
                if (!int.TryParse(part, out int n) || n < 0 || n > 255) return false;
                foreach (char c in part) if (c < '0' || c > '9') return false;
            }
            return true;
        }
    }
}
