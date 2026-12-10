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
        private List<IPEndPoint> broadcastEndPoints = new List<IPEndPoint>();
        private volatile string currentHostBeaconPayload = "";
        private IPEndPoint hostEndPoint;
        private float lastBeaconTime;
        private float lastProbeTime;
        private float lastClientHeartbeat;
        private float lastHostPacketTime;
#if UNITY_ANDROID && !UNITY_EDITOR
        private AndroidJavaObject androidMulticastLock;
#endif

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

        private void Awake()
        {
            Application.runInBackground = true;
        }

        public static List<IPEndPoint> GetAllBroadcastEndPoints(int port)
        {
            var results = new List<IPEndPoint>();
            var seen = new HashSet<string>();
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (UnicastIPAddressInformation ip in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ip.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        string ipStr = ip.Address.ToString();
                        if (ipStr.StartsWith("169.254.")) continue;

                        IPAddress mask = ip.IPv4Mask;
                        if (mask == null) continue;
                        byte[] ipBytes = ip.Address.GetAddressBytes();
                        byte[] maskBytes = mask.GetAddressBytes();
                        if (ipBytes.Length != 4 || maskBytes.Length != 4) continue;

                        byte[] bcastBytes = new byte[4];
                        for (int i = 0; i < 4; i++)
                        {
                            bcastBytes[i] = (byte)(ipBytes[i] | ~maskBytes[i]);
                        }
                        var bcastAddr = new IPAddress(bcastBytes);
                        string key = bcastAddr.ToString();
                        if (seen.Add(key))
                        {
                            results.Add(new IPEndPoint(bcastAddr, port));
                        }
                    }
                }
            }
            catch { }

            if (seen.Add("255.255.255.255"))
            {
                results.Add(new IPEndPoint(IPAddress.Broadcast, port));
            }
            return results;
        }

        private static void SuppressUdpConnReset(UdpClient client)
        {
            if (client == null) return;
            try
            {
                const int SIO_UDP_CONNRESET = -1744830452;
                client.Client.IOControl((IOControlCode)SIO_UDP_CONNRESET, new byte[] { 0, 0, 0, 0 }, null);
            }
            catch { }
        }

        private void AcquireAndroidMulticastLock()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (androidMulticastLock != null) return;
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var context = activity.Call<AndroidJavaObject>("getApplicationContext"))
                using (var wifiManager = context.Call<AndroidJavaObject>("getSystemService", "wifi"))
                {
                    if (wifiManager != null)
                    {
                        androidMulticastLock = wifiManager.Call<AndroidJavaObject>("createMulticastLock", "SpacewalkLanDiscovery");
                        androidMulticastLock.Call("setReferenceCounted", false);
                        androidMulticastLock.Call("acquire");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[LanSpacewalkNetwork] Android MulticastLock warning: {ex.Message}");
            }
#endif
        }

        private void ReleaseAndroidMulticastLock()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (androidMulticastLock == null) return;
            try
            {
                if (androidMulticastLock.Call<bool>("isHeld"))
                {
                    androidMulticastLock.Call("release");
                }
                androidMulticastLock.Dispose();
            }
            catch { }
            androidMulticastLock = null;
#endif
        }

        private void RefreshLocalIpCache()
        {
            localIpCached = GetLocalIPv4();
            localIpSet = GetAllLocalIPv4s();
            broadcastEndPoints = GetAllBroadcastEndPoints(SpacewalkConstants.LanDiscoveryPort);
        }

        private string BuildHostBeaconPayload()
        {
            int players = 1 + connectedClients.Count;
            return $"SW_BEACON|{hostRoomName}|{hostColorHex}|{SpacewalkConstants.LanGamePort}|{players}|{localInstanceId}";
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
                AcquireAndroidMulticastLock();
                gameSocket = new UdpClient();
                gameSocket.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                gameSocket.Client.Bind(new IPEndPoint(IPAddress.Any, SpacewalkConstants.LanGamePort));
                gameSocket.EnableBroadcast = true;
                SuppressUdpConnReset(gameSocket);
                running = true;
                IsHost = true;
                IsConnected = true;
                lastBeaconTime = -10f;
                currentHostBeaconPayload = BuildHostBeaconPayload();

                receiveThread = new Thread(ReceiveLoop) { IsBackground = true };
                receiveThread.Start();

                // Ensure discovery socket is listening so we can answer unicast SW_PROBE requests immediately
                if (!discovering)
                {
                    StartDiscovery();
                }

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
            AcquireAndroidMulticastLock();
            try
            {
                discoveryClient = new UdpClient();
                discoveryClient.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                discoveryClient.Client.Bind(new IPEndPoint(IPAddress.Any, SpacewalkConstants.LanDiscoveryPort));
                discoveryClient.EnableBroadcast = true;
                SuppressUdpConnReset(discoveryClient);
                discovering = true;
                lastProbeTime = -10f;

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
                SuppressUdpConnReset(gameSocket);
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
            currentHostBeaconPayload = "";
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

            // Broadcast LAN discovery beacon to every active subnet broadcast + 255.255.255.255 when hosting
            if (IsHost && IsConnected && now - lastBeaconTime >= 0.75f)
            {
                lastBeaconTime = now;
                string beacon = BuildHostBeaconPayload();
                currentHostBeaconPayload = beacon;
                SendBroadcastToAllSubnets(gameSocket, beacon);
            }

            // Active LAN probe so hosts can reply unicast directly (bypasses Android/router broadcast filtering)
            if (discovering && discoveryClient != null && now - lastProbeTime >= 1.0f)
            {
                lastProbeTime = now;
                if (broadcastEndPoints == null || broadcastEndPoints.Count == 0)
                {
                    RefreshLocalIpCache();
                }
                SendBroadcastToAllSubnets(discoveryClient, $"SW_PROBE|{localInstanceId}");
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

        private void SendBroadcastToAllSubnets(UdpClient client, string text)
        {
            if (client == null || string.IsNullOrEmpty(text)) return;
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            if (broadcastEndPoints == null || broadcastEndPoints.Count == 0)
            {
                try { client.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Broadcast, SpacewalkConstants.LanDiscoveryPort)); } catch { }
                return;
            }
            for (int i = 0; i < broadcastEndPoints.Count; i++)
            {
                try { client.Send(bytes, bytes.Length, broadcastEndPoints[i]); } catch { }
            }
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
                    if (msg.StartsWith("SW_PROBE|"))
                    {
                        string[] probeParts = msg.Split('|');
                        if (probeParts.Length >= 2 && probeParts[1] == localInstanceId)
                        {
                            continue;
                        }
                        string reply = currentHostBeaconPayload;
                        if (IsHost && IsConnected && !string.IsNullOrEmpty(reply))
                        {
                            try
                            {
                                byte[] replyBytes = Encoding.UTF8.GetBytes(reply);
                                discoveryClient.Send(replyBytes, replyBytes.Length, remote);
                            }
                            catch { }
                        }
                        continue;
                    }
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
            ReleaseAndroidMulticastLock();
        }
    }
}
