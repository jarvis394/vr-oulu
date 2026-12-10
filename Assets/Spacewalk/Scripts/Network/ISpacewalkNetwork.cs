using System;
using System.Collections.Generic;

namespace Spacewalk
{
    public interface ISpacewalkNetwork
    {
        bool IsConnected { get; }
        bool IsHost { get; }
        string StatusText { get; }
        int RemotePeerCount { get; }

        void StartHost(string roomName);
        void StartDiscovery();
        void StopDiscovery();
        IReadOnlyList<DiscoveredHostInfo> GetDiscoveredHosts();
        void JoinAddress(string address, int port);
        void Disconnect();

        void SendPose(PlayerPosePacket pose);
        void BroadcastState(SpacewalkStatePacket state);
        void SendControlCommand(string command); // "START", "LOBBY", "NEXT_TASK"

        void Poll();

        event Action<SpacewalkStatePacket> OnStateReceived;
        event Action<string, PlayerPosePacket> OnPeerPoseReceived;
        event Action<string> OnControlCommandReceived;
    }
}
