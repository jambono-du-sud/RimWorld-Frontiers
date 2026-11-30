using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading;
using System.Threading.Tasks;

namespace RimWorldFrontiers.Sessions
{
    [DataContract]
    internal sealed class LanLobbyBeacon
    {
        [DataMember(Order = 1)] public int Version;
        [DataMember(Order = 2)] public string SessionId;
        [DataMember(Order = 3)] public string HostName;
        [DataMember(Order = 4)] public string ColonyName;
        [DataMember(Order = 5)] public int Port;
        [DataMember(Order = 6)] public int PlayerCount;
        [DataMember(Order = 7)] public bool Locked;
    }

    public sealed class DiscoveredLobby
    {
        public string SessionId { get; internal set; }
        public string HostName { get; internal set; }
        public string ColonyName { get; internal set; }
        public string Address { get; internal set; }
        public int Port { get; internal set; }
        public int PlayerCount { get; internal set; }
        public bool Locked { get; internal set; }
        internal DateTime LastSeenUtc { get; set; }
    }

    // Multicast discovery works across a LAN and loops back between game processes
    // running on the same computer. It is separate from TCP gameplay traffic.
    public sealed class LanLobbyDiscovery : IDisposable
    {
        private const int DiscoveryPort = 27856;
        private const int BeaconVersion = 1;
        private static readonly IPAddress GroupAddress = IPAddress.Parse("239.255.42.99");
        private readonly ConcurrentDictionary<string, DiscoveredLobby> found =
            new ConcurrentDictionary<string, DiscoveredLobby>(StringComparer.Ordinal);
        private readonly CancellationTokenSource shutdown = new CancellationTokenSource();
        private readonly UdpClient receiver;
        private readonly UdpClient sender;
        private readonly Task receiveTask;
        private readonly object beaconLock = new object();
        private LanLobbyBeacon currentBeacon;
        private Task beaconTask;
        private int disposed;

        public LanLobbyDiscovery()
        {
            Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            socket.ExclusiveAddressUse = false;
            socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            socket.Bind(new IPEndPoint(IPAddress.Any, DiscoveryPort));
            receiver = new UdpClient { Client = socket };
            receiver.JoinMulticastGroup(GroupAddress);

            sender = new UdpClient(AddressFamily.InterNetwork);
            sender.MulticastLoopback = true;
            sender.Ttl = 1;
            receiveTask = Task.Run((Func<Task>)ReceiveLoopAsync);
        }

        public IList<DiscoveredLobby> GetLobbies()
        {
            DateTime cutoff = DateTime.UtcNow.AddSeconds(-5);
            List<DiscoveredLobby> result = new List<DiscoveredLobby>();
            foreach (KeyValuePair<string, DiscoveredLobby> entry in found)
            {
                if (entry.Value.LastSeenUtc < cutoff)
                {
                    DiscoveredLobby ignored;
                    found.TryRemove(entry.Key, out ignored);
                }
                else result.Add(entry.Value);
            }
            result.Sort((a, b) => string.Compare(a.HostName, b.HostName, StringComparison.OrdinalIgnoreCase));
            return result.AsReadOnly();
        }

        public void UpdateHost(string sessionId, string hostName, string colonyName, int port, int playerCount, bool locked)
        {
            if (Volatile.Read(ref disposed) != 0) return;
            lock (beaconLock)
            {
                currentBeacon = new LanLobbyBeacon
                {
                    Version = BeaconVersion,
                    SessionId = sessionId,
                    HostName = hostName,
                    ColonyName = colonyName,
                    Port = port,
                    PlayerCount = playerCount,
                    Locked = locked
                };
                if (beaconTask == null) beaconTask = Task.Run((Func<Task>)BeaconLoopAsync);
            }
        }

        public void StopHosting()
        {
            lock (beaconLock) currentBeacon = null;
        }

        private async Task BeaconLoopAsync()
        {
            IPEndPoint destination = new IPEndPoint(GroupAddress, DiscoveryPort);
            while (!shutdown.IsCancellationRequested)
            {
                LanLobbyBeacon beacon;
                lock (beaconLock) beacon = currentBeacon;
                if (beacon != null)
                {
                    try
                    {
                        byte[] bytes = Serialize(beacon);
                        await sender.SendAsync(bytes, bytes.Length, destination).ConfigureAwait(false);
                    }
                    catch (ObjectDisposedException) { break; }
                    catch (SocketException) { }
                    catch (IOException) { }
                }
                try { await Task.Delay(1000, shutdown.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
        }

        private async Task ReceiveLoopAsync()
        {
            while (!shutdown.IsCancellationRequested)
            {
                try
                {
                    UdpReceiveResult packet = await receiver.ReceiveAsync().ConfigureAwait(false);
                    LanLobbyBeacon beacon = Deserialize(packet.Buffer);
                    if (beacon == null || beacon.Version != BeaconVersion ||
                        string.IsNullOrWhiteSpace(beacon.SessionId) || beacon.SessionId.Length > 64 ||
                        beacon.Port < 1 || beacon.Port > 65535 ||
                        string.IsNullOrWhiteSpace(beacon.HostName) || beacon.HostName.Length > 24)
                        continue;

                    DiscoveredLobby lobby = new DiscoveredLobby
                    {
                        SessionId = beacon.SessionId,
                        HostName = beacon.HostName,
                        ColonyName = string.IsNullOrWhiteSpace(beacon.ColonyName) ? "Colonie inconnue" : beacon.ColonyName,
                        Address = packet.RemoteEndPoint.Address.ToString(),
                        Port = beacon.Port,
                        PlayerCount = Math.Max(1, Math.Min(64, beacon.PlayerCount)),
                        Locked = beacon.Locked,
                        LastSeenUtc = DateTime.UtcNow
                    };
                    found.AddOrUpdate(lobby.SessionId, lobby, (key, old) => lobby);
                }
                catch (ObjectDisposedException) { break; }
                catch (SocketException) { if (shutdown.IsCancellationRequested) break; }
                catch (SerializationException) { }
                catch (IOException) { }
                catch { }
            }
        }

        private static byte[] Serialize(LanLobbyBeacon beacon)
        {
            using (MemoryStream stream = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(LanLobbyBeacon)).WriteObject(stream, beacon);
                return stream.ToArray();
            }
        }

        private static LanLobbyBeacon Deserialize(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 2048) return null;
            using (MemoryStream stream = new MemoryStream(bytes))
                return new DataContractJsonSerializer(typeof(LanLobbyBeacon)).ReadObject(stream) as LanLobbyBeacon;
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            shutdown.Cancel();
            StopHosting();
            try { receiver.Close(); } catch { }
            try { sender.Close(); } catch { }
        }
    }
}