using System;
using System.Collections.Generic;
using RimWorldFrontiers.Networking;

namespace RimWorldFrontiers.Sessions
{
    // All methods are called by the game thread. Network worker threads only enqueue HostMessage values.
    public sealed class HostSessionRegistry
    {
        private readonly Dictionary<int, SessionPlayer> playersByPeer = new Dictionary<int, SessionPlayer>();
        private readonly HashSet<int> connectedPeers = new HashSet<int>();

        public Guid SessionId { get; private set; }
        public Guid HostPlayerId { get; private set; }
        public string HostPlayerName { get; private set; }

        public HostSessionRegistry(string hostPlayerName)
        {
            if (string.IsNullOrWhiteSpace(hostPlayerName)) throw new ArgumentException("Host player name is required.", nameof(hostPlayerName));
            HostPlayerName = hostPlayerName.Trim();
            if (HostPlayerName.Length > ProtocolCodec.MaxPlayerNameLength)
                throw new ArgumentException("Host player name is too long.", nameof(hostPlayerName));
            SessionId = Guid.NewGuid();
            HostPlayerId = Guid.NewGuid();
        }

        public void OnPeerConnected(int peerId)
        {
            if (peerId <= 0) throw new ArgumentOutOfRangeException(nameof(peerId));
            connectedPeers.Add(peerId);
        }

        public void OnPeerDisconnected(int peerId)
        {
            connectedPeers.Remove(peerId);
            playersByPeer.Remove(peerId);
        }

        public bool TryAcceptHello(int peerId, ProtocolMessage hello, out ProtocolMessage response)
        {
            response = null;
            if (!connectedPeers.Contains(peerId)) return false;

            if (playersByPeer.ContainsKey(peerId))
            {
                response = Reject("This connection has already completed its handshake.");
                return false;
            }
            if (hello == null || hello.Type != "hello")
            {
                response = Reject("The first protocol message must be hello.");
                return false;
            }
            if (hello.Version != ProtocolCodec.CurrentVersion)
            {
                response = Reject("Protocol version mismatch. Host supports version " + ProtocolCodec.CurrentVersion + ".");
                return false;
            }
            if (string.IsNullOrWhiteSpace(hello.PlayerName) || hello.PlayerName.Length > ProtocolCodec.MaxPlayerNameLength)
            {
                response = Reject("Player name is missing or too long.");
                return false;
            }

            Guid playerId = Guid.NewGuid();
            playersByPeer.Add(peerId, new SessionPlayer(peerId, playerId, hello.PlayerName.Trim(), false));
            response = new ProtocolMessage
            {
                Version = ProtocolCodec.CurrentVersion,
                Type = "welcome",
                MessageId = Guid.NewGuid().ToString("N"),
                PlayerId = playerId.ToString("N"),
                SessionId = SessionId.ToString("N")
            };
            return true;
        }

        public IList<SessionPlayer> GetPlayersSnapshot()
        {
            List<SessionPlayer> result = new List<SessionPlayer>();
            result.Add(new SessionPlayer(0, HostPlayerId, HostPlayerName, true));
            foreach (SessionPlayer player in playersByPeer.Values) result.Add(player);
            return result.AsReadOnly();
        }

        private static ProtocolMessage Reject(string reason)
        {
            return new ProtocolMessage
            {
                Version = ProtocolCodec.CurrentVersion,
                Type = "reject",
                MessageId = Guid.NewGuid().ToString("N"),
                Error = reason
            };
        }
    }

    public sealed class SessionPlayer
    {
        public int PeerId { get; private set; }
        public Guid PlayerId { get; private set; }
        public string Name { get; private set; }
        public bool IsHost { get; private set; }

        public SessionPlayer(int peerId, Guid playerId, string name, bool isHost)
        {
            PeerId = peerId;
            PlayerId = playerId;
            Name = name;
            IsHost = isHost;
        }
    }
}