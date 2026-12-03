using System;
using System.Collections.Generic;
using RimWorldFrontiers.Networking;

namespace RimWorldFrontiers.Sessions
{
    // All methods are called by the game thread. Network worker threads only enqueue HostMessage values.
    public sealed class HostSessionRegistry
    {
        private readonly Dictionary<int, SessionPlayer> playersByPeer = new Dictionary<int, SessionPlayer>();
        private readonly Dictionary<string, SessionPlayer> retainedPlayersByToken = new Dictionary<string, SessionPlayer>(StringComparer.Ordinal);
        private readonly HashSet<int> connectedPeers = new HashSet<int>();

        public Guid SessionId { get; private set; }
        public Guid HostPlayerId { get; private set; }
        public string HostPlayerName { get; private set; }

        public HostSessionRegistry(string hostPlayerName) : this(hostPlayerName, Guid.NewGuid(), Guid.NewGuid())
        {
        }

        public HostSessionRegistry(string hostPlayerName, Guid sessionId, Guid hostPlayerId)
        {
            if (string.IsNullOrWhiteSpace(hostPlayerName)) throw new ArgumentException("Host player name is required.", nameof(hostPlayerName));
            HostPlayerName = hostPlayerName.Trim();
            if (HostPlayerName.Length > ProtocolCodec.MaxPlayerNameLength)
                throw new ArgumentException("Host player name is too long.", nameof(hostPlayerName));
            SessionId = sessionId;
            HostPlayerId = hostPlayerId;
        }

        public void RestorePlayer(string playerId, string name, string reconnectToken)
        {
            Guid parsed;
            if (!Guid.TryParse(playerId, out parsed) || string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(reconnectToken))
                return;
            SessionPlayer player = new SessionPlayer(0, parsed, name, false, reconnectToken);
            retainedPlayersByToken[reconnectToken] = player;
        }

        public IList<SessionPlayer> GetRetainedPlayers()
        {
            return new List<SessionPlayer>(retainedPlayersByToken.Values).AsReadOnly();
        }

        public IList<SessionPlayer> GetConnectedPlayers()
        {
            return new List<SessionPlayer>(playersByPeer.Values).AsReadOnly();
        }

        public bool AreAllPlayersConnected()
        {
            if (playersByPeer.Count != retainedPlayersByToken.Count) return false;
            foreach (SessionPlayer retained in retainedPlayersByToken.Values)
            {
                bool found = false;
                foreach (SessionPlayer active in playersByPeer.Values)
                    if (active.PlayerId == retained.PlayerId) { found = true; break; }
                if (!found) return false;
            }
            return true;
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
            if (!string.IsNullOrEmpty(hello.SessionId) && hello.SessionId != SessionId.ToString("N"))
            {
                response = Reject("The saved reconnect token belongs to a different session.");
                return false;
            }

            SessionPlayer player = null;
            if (!string.IsNullOrEmpty(hello.ReconnectToken))
            {
                if (!retainedPlayersByToken.TryGetValue(hello.ReconnectToken, out player))
                {
                    response = Reject("Reconnect token is invalid or expired.");
                    return false;
                }
                foreach (KeyValuePair<int, SessionPlayer> active in playersByPeer)
                {
                    if (active.Value.PlayerId == player.PlayerId)
                    {
                        response = Reject("This player is already connected.");
                        return false;
                    }
                }
                player = new SessionPlayer(peerId, player.PlayerId, player.Name, false, player.ReconnectToken);
                retainedPlayersByToken[hello.ReconnectToken] = player;
            }
            else
            {
                foreach (SessionPlayer existing in retainedPlayersByToken.Values)
                {
                    if (string.Equals(existing.Name, hello.PlayerName.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        response = Reject("That player name is already registered in this session.");
                        return false;
                    }
                }
                player = new SessionPlayer(peerId, Guid.NewGuid(), hello.PlayerName.Trim(), false, Guid.NewGuid().ToString("N"));
                retainedPlayersByToken[player.ReconnectToken] = player;
            }

            playersByPeer.Add(peerId, player);
            response = new ProtocolMessage
            {
                Version = ProtocolCodec.CurrentVersion,
                Type = "welcome",
                MessageId = Guid.NewGuid().ToString("N"),
                PlayerId = player.PlayerId.ToString("N"),
                SessionId = SessionId.ToString("N"),
                ReconnectToken = player.ReconnectToken
            };
            return true;
        }

        public IList<SessionPlayer> GetPlayersSnapshot()
        {
            List<SessionPlayer> result = new List<SessionPlayer>();
            result.Add(new SessionPlayer(0, HostPlayerId, HostPlayerName, true, null));
            foreach (SessionPlayer player in retainedPlayersByToken.Values)
                result.Add(player);
            return result.AsReadOnly();
        }

        public SessionPlayer GetPlayerForPeer(int peerId)
        {
            SessionPlayer player;
            return playersByPeer.TryGetValue(peerId, out player) ? player : null;
        }

        public bool TryGetPeerId(string playerId, out int peerId)
        {
            foreach (KeyValuePair<int, SessionPlayer> entry in playersByPeer)
            {
                if (entry.Value.PlayerId.ToString("N") == playerId)
                {
                    peerId = entry.Key;
                    return true;
                }
            }
            peerId = 0;
            return false;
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
        public string ReconnectToken { get; private set; }

        public SessionPlayer(int peerId, Guid playerId, string name, bool isHost, string reconnectToken)
        {
            PeerId = peerId;
            PlayerId = playerId;
            Name = name;
            IsHost = isHost;
            ReconnectToken = reconnectToken;
        }
    }
}