using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace Spacewalk
{
    /// <summary>
    /// Zero-dependency Local Wi-Fi / Mobile Hotspot networking using UDP broadcast discovery (47777)
    /// and lightweight UDP JSON state/pose sync (47778). Broadcasts each phone's bot callsign & color.
    /// </summary>
    public class LanSpacewalkNetwork : MonoBehaviour, ISpacewalkNetwork
    {
        private UdpClient discoveryClient;
        private UdpClient gameSocket;
        private Thread discoveryThread;
        private Thread receiveThread;
        private volatile bool running;
        private volatile bool discovering;

        private string hostRoomName = "Cliffe";
        private string hostColorHex = "#2B86FF";
        private string localIpCached = "127.0.0.1";
        private readonly string localInstanceId = Guid.NewGuid().ToString("N").Substring(0, 8);
        private HashSet<string> localIpSet = new HashSet<string> { "127.0.0.1" };
        private IPEndPoint hostEndPoint;
        private float lastBeaconTime;
        private float lastClientHeartbeat;
        private float lastHostPacketTime;

        private readonly Dictionary<string, IPEndPoint> connectedClients = new Dictionary<string, IPEndPoint>();
        private readonly Dictionary<string, float> clientLastSeen = new Dictionary<string, float>();
        private readonly Dictionary<string, DiscoveredHostInfo> discoveredHosts = new Dictionary<string, DiscoveredHostInfo>();
        private readonly List<DiscoveredHostInfo> discoveredCache = new List<DiscoveredHostInfo>();

        private readonly ConcurrentQueue<IncomingDatagram> incomingQueue = new ConcurrentQueue<IncomingDatagram>();
        private readonly ConcurrentQueue<DiscoveredHostInfo> discoveryQueue = new ConcurrentQueue<DiscoveredHostInfo>();

        private struct IncomingDatagram
        {
            public IPEndPoint Sender;
            public string Payload;
        }

        public bool IsConnected { get; private set; }
        public bool IsHost { get; private set; }
        public string StatusText { get; private set; } = "Offline";
        public string HostRoomName => hostRoomName;
        public string HostColorHex => hostColorHex;
        public string ConnectedHostIp => hostEndPoint != null ? hostEndPoint.Address.ToString() : localIpCached;
        public int RemotePeerCount => IsHost ? connectedClients.Count : (IsConnected && Time.realtimeSinceStartup - lastHostPacketTime < 5.5f ? 1 : 0);

        public event Action<SpacewalkStatePacket> OnStateReceived;
        public event Action<string, PlayerPosePacket> OnPeerPoseReceived;
        public event Action<string> OnControlCommandReceived;

        public static HashSet<string> GetAllLocalIPv4s()
        {
            var ips = new HashSet<string> { "127.0.0.1" };
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (UnicastIPAddressInformation ip in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ip.Address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            string s = ip.Address.ToString();
                            if (!s.StartsWith("169.254.")) ips.Add(s);
                        }
                    }
                }
            }
            catch { }
            return ips;
        }

        public static string GetLocalIPv4()
        {
            string fallback = null;
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (UnicastIPAddressInformation ip in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ip.Address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            string s = ip.Address.ToString();
                            if (s.StartsWith("169.254.")) continue;
                            // Prefer standard LAN Wi-Fi subnets over VPN/CGNAT (e.g. Tailscale 100.x)
                            if (s.StartsWith("192.168.") || s.StartsWith("10.")) return s;
                            if (fallback == null) fallback = s;
                        }
                    }
                }
            }
            catch { }
            return fallback ?? "127.0.0.1";
        }

        private void RefreshLocalIpCache()
        {
            localIpCached = GetLocalIPv4();
            localIpSet = GetAllLocalIPv4s();
        }

        public void StartHost(string roomName)
        {
            StartHost(roomName, SpacewalkDeviceIdentity.DeviceColorHex);
        }

        public void StartHost(string roomName, string colorHex)
        {
            Disconnect();
            hostRoomName = string.IsNullOrWhiteSpace(roomName) ? SpacewalkDeviceIdentity.DeviceName : roomName.Trim();
            hostColorHex = string.IsNullOrWhiteSpace(colorHex) ? SpacewalkDeviceIdentity.DeviceColorHex : colorHex.Trim();
            RefreshLocalIpCache();

            try
            {
                gameSocket = new UdpClient(SpacewalkConstants.LanGamePort);
                gameSocket.EnableBroadcast = true;
                running = true;
                IsHost = true;
                IsConnected = true;
                lastBeaconTime = -10f;

                receiveThread = new Thread(ReceiveLoop) { IsBackground = true };
                receiveThread.Start();

                StatusText = $"Hosting {hostRoomName} {localIpCached}";
            }
            catch (Exception ex)
            {
                StatusText = $"Host error {ex.Message}";
                Disconnect();
            }
        }

        public void StartDiscovery()
        {
            RefreshLocalIpCache();
            StopDiscovery();
            try
            {
                discoveryClient = new UdpClient();
                discoveryClient.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                discoveryClient.Client.Bind(new IPEndPoint(IPAddress.Any, SpacewalkConstants.LanDiscoveryPort));
                discoveryClient.EnableBroadcast = true;
                discovering = true;

                discoveryThread = new Thread(DiscoveryLoop) { IsBackground = true };
                discoveryThread.Start();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[LanSpacewalkNetwork] Discovery bind warning: {ex.Message}");
            }
        }

        public void StopDiscovery()
        {
            discovering = false;
            try { discoveryClient?.Close(); } catch { }
            discoveryClient = null;
        }

        public IReadOnlyList<DiscoveredHostInfo> GetDiscoveredHosts()
        {
            float now = Time.realtimeSinceStartup;
            discoveredCache.Clear();
            List<string> stale = null;
            foreach (var kv in discoveredHosts)
            {
                if (now - kv.Value.lastSeenRealtime > 4.5f)
                {
                    if (stale == null) stale = new List<string>();
                    stale.Add(kv.Key);
                }
                else if (kv.Value.ipAddress != localIpCached && !localIpSet.Contains(kv.Value.ipAddress))
                {
                    discoveredCache.Add(kv.Value);
                }
            }
            if (stale != null)
            {
                foreach (string k in stale) discoveredHosts.Remove(k);
            }
            return discoveredCache;
        }

        public void JoinAddress(string address, int port)
        {
            Disconnect();
            RefreshLocalIpCache();
            try
            {
                if (!IPAddress.TryParse(address.Trim(), out IPAddress ip))
                {
                    StatusText = "Invalid IP address";
                    return;
                }

                hostEndPoint = new IPEndPoint(ip, port > 0 ? port : SpacewalkConstants.LanGamePort);
                gameSocket = new UdpClient(0);
                running = true;
                IsHost = false;
                IsConnected = true;
                lastHostPacketTime = Time.realtimeSinceStartup;
                lastClientHeartbeat = -10f;

                receiveThread = new Thread(ReceiveLoop) { IsBackground = true };
                receiveThread.Start();

                SendRaw($"HELLO|{SpacewalkDeviceIdentity.DeviceName}|{SpacewalkDeviceIdentity.DeviceColorHex}", hostEndPoint);
                StatusText = $"Connected {hostEndPoint.Address}";
            }
            catch (Exception ex)
            {
                StatusText = $"Join error {ex.Message}";
                Disconnect();
            }
        }

        public void Disconnect()
        {
            if (IsConnected && !IsHost && hostEndPoint != null)
            {
                SendRaw("BYE|CLIENT", hostEndPoint);
            }

            running = false;
            IsConnected = false;
            IsHost = false;
            connectedClients.Clear();
            clientLastSeen.Clear();
            hostEndPoint = null;

            try { gameSocket?.Close(); } catch { }
            gameSocket = null;
            StatusText = "Offline";
        }

        public void SendPose(PlayerPosePacket pose)
        {
            if (!IsConnected || IsHost || hostEndPoint == null) return;
            string payload = "POSE|" + JsonUtility.ToJson(pose);
            SendRaw(payload, hostEndPoint);
        }

        public void BroadcastState(SpacewalkStatePacket state)
        {
            if (!IsConnected || !IsHost || connectedClients.Count == 0) return;
            string payload = "STATE|" + JsonUtility.ToJson(state);
            byte[] data = Encoding.UTF8.GetBytes(payload);
            foreach (var ep in connectedClients.Values)
            {
                try { gameSocket?.Send(data, data.Length, ep); } catch { }
            }
        }

        public void SendControlCommand(string command)
        {
            if (!IsConnected) return;
            if (IsHost)
            {
                OnControlCommandReceived?.Invoke(command);
            }
            else if (hostEndPoint != null)
            {
                SendRaw("CMD|" + command, hostEndPoint);
            }
        }

        public void Poll()
        {
            float now = Time.realtimeSinceStartup;

            // Broadcast LAN discovery beacon with bot callsign, color, and instance ID when hosting
            if (IsHost && IsConnected && now - lastBeaconTime >= 0.75f)
            {
                lastBeaconTime = now;
                int players = 1 + connectedClients.Count;
                string beacon = $"SW_BEACON|{hostRoomName}|{hostColorHex}|{SpacewalkConstants.LanGamePort}|{players}|{localInstanceId}";
                SendRaw(beacon, new IPEndPoint(IPAddress.Broadcast, SpacewalkConstants.LanDiscoveryPort));
            }

            // Client keepalive heartbeat so Host knows we are still in the room
            if (!IsHost && IsConnected && hostEndPoint != null && now - lastClientHeartbeat >= 0.8f)
            {
                lastClientHeartbeat = now;
                SendRaw($"HELLO|{SpacewalkDeviceIdentity.DeviceName}|{SpacewalkDeviceIdentity.DeviceColorHex}", hostEndPoint);
            }

            // Drain discovered hosts
            while (discoveryQueue.TryDequeue(out DiscoveredHostInfo info))
            {
                info.lastSeenRealtime = now;
                discoveredHosts[info.ipAddress] = info;
            }

            // Drain game packets on main thread
            while (incomingQueue.TryDequeue(out IncomingDatagram dgram))
            {
                HandleDatagram(dgram);
            }

            // Prune timed-out clients on host
            if (IsHost && clientLastSeen.Count > 0)
            {
                List<string> expired = null;
                foreach (var kv in clientLastSeen)
                {
                    if (now - kv.Value > 5.0f)
                    {
                        if (expired == null) expired = new List<string>();
                        expired.Add(kv.Key);
                    }
                }
                if (expired != null)
                {
                    foreach (string k in expired)
                    {
                        clientLastSeen.Remove(k);
                        connectedClients.Remove(k);
                    }
                }
            }
        }

        private void HandleDatagram(IncomingDatagram dgram)
        {
            string peerKey = dgram.Sender.ToString();
            int sep = dgram.Payload.IndexOf('|');
            if (sep <= 0) return;

            string tag = dgram.Payload.Substring(0, sep);
            string body = dgram.Payload.Substring(sep + 1);

            if (IsHost)
            {
                if (tag == "BYE")
                {
                    clientLastSeen.Remove(peerKey);
                    connectedClients.Remove(peerKey);
                    return;
                }

                connectedClients[peerKey] = dgram.Sender;
                clientLastSeen[peerKey] = Time.realtimeSinceStartup;

                if (tag == "POSE")
                {
                    try
                    {
                        PlayerPosePacket pose = JsonUtility.FromJson<PlayerPosePacket>(body);
                        OnPeerPoseReceived?.Invoke(peerKey, pose);
                    }
                    catch { }
                }
                else if (tag == "CMD")
                {
                    OnControlCommandReceived?.Invoke(body);
                }
            }
            else
            {
                lastHostPacketTime = Time.realtimeSinceStartup;
                if (tag == "STATE")
                {
                    try
                    {
                        SpacewalkStatePacket state = JsonUtility.FromJson<SpacewalkStatePacket>(body);
                        OnStateReceived?.Invoke(state);
                    }
                    catch { }
                }
            }
        }

        private void SendRaw(string text, IPEndPoint ep)
        {
            if (gameSocket == null || ep == null) return;
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(text);
                gameSocket.Send(bytes, bytes.Length, ep);
            }
            catch { }
        }

        private void ReceiveLoop()
        {
            while (running && gameSocket != null)
            {
                try
                {
                    IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                    byte[] data = gameSocket.Receive(ref remote);
                    string msg = Encoding.UTF8.GetString(data);
                    incomingQueue.Enqueue(new IncomingDatagram { Sender = remote, Payload = msg });
                }
                catch
                {
                    if (!running) break;
                }
            }
        }

        private void DiscoveryLoop()
        {
            while (discovering && discoveryClient != null)
            {
                try
                {
                    IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                    byte[] data = discoveryClient.Receive(ref remote);
                    string msg = Encoding.UTF8.GetString(data);
                    if (msg.StartsWith("SW_BEACON|"))
                    {
                        string[] parts = msg.Split('|');
                        if (parts.Length >= 6 && parts[5] == localInstanceId)
                        {
                            continue;
                        }
                        if (parts.Length >= 5 && int.TryParse(parts[3], out int port))
                        {
                            int.TryParse(parts[4], out int count);
                            discoveryQueue.Enqueue(new DiscoveredHostInfo
                            {
                                hostName = parts[1],
                                colorHex = parts[2],
                                ipAddress = remote.Address.ToString(),
                                port = port,
                                playerCount = Mathf.Max(1, count)
                            });
                        }
                        else if (parts.Length >= 3 && int.TryParse(parts[2], out int legacyPort))
                        {
                            discoveryQueue.Enqueue(new DiscoveredHostInfo
                            {
                                hostName = parts[1],
                                colorHex = "#2B86FF",
                                ipAddress = remote.Address.ToString(),
                                port = legacyPort,
                                playerCount = 1
                            });
                        }
                    }
                }
                catch
                {
                    if (!discovering) break;
                }
            }
        }

        private void OnDestroy()
        {
            StopDiscovery();
            Disconnect();
        }
    }
}
