using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace RimWorldFrontiers.Networking
{
    public sealed class HostServer : IDisposable
    {
        private readonly TcpListener listener;
        private readonly CancellationTokenSource shutdown = new CancellationTokenSource();
        private readonly ConcurrentDictionary<int, PeerConnection> clients = new ConcurrentDictionary<int, PeerConnection>();
        private readonly ConcurrentQueue<HostMessage> incoming = new ConcurrentQueue<HostMessage>();
        private int nextPeerId;
        private Task acceptTask;
        private int disposed;

        public HostServer(IPAddress bindAddress, int port)
        {
            if (bindAddress == null) throw new ArgumentNullException(nameof(bindAddress));
            if (port < 1 || port > 65535) throw new ArgumentOutOfRangeException(nameof(port));
            listener = new TcpListener(bindAddress, port);
        }

        public void Start()
        {
            if (Volatile.Read(ref disposed) != 0) throw new ObjectDisposedException(nameof(HostServer));
            if (acceptTask != null) throw new InvalidOperationException("Host is already started.");
            listener.Start();
            acceptTask = Task.Run((Func<Task>)AcceptLoopAsync);
        }

        public bool TryDequeue(out HostMessage message) { return incoming.TryDequeue(out message); }

        public bool DisconnectPeer(int peerId)
        {
            PeerConnection peer;
            if (!clients.TryGetValue(peerId, out peer)) return false;
            peer.Close();
            return true;
        }

        public async Task SendToAsync(int peerId, string payload, CancellationToken token)
        {
            PeerConnection peer;
            if (!clients.TryGetValue(peerId, out peer))
                throw new InvalidOperationException("Peer is no longer connected.");

            using (CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(token, shutdown.Token))
            {
                await peer.SendLock.WaitAsync(linked.Token).ConfigureAwait(false);
                try
                {
                    if (peer.IsClosed) throw new IOException("Peer connection is closed.");
                    await PacketFraming.WriteAsync(peer.Client.GetStream(), payload, linked.Token).ConfigureAwait(false);
                }
                finally { peer.SendLock.Release(); }
            }
        }

        public async Task BroadcastAsync(string payload, CancellationToken token)
        {
            List<Task> sends = new List<Task>();
            foreach (KeyValuePair<int, PeerConnection> entry in clients)
                sends.Add(SendToAsync(entry.Key, payload, token));
            await Task.WhenAll(sends).ConfigureAwait(false);
        }

        private async Task AcceptLoopAsync()
        {
            while (!shutdown.IsCancellationRequested)
            {
                TcpClient client = null;
                try
                {
                    client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                    client.NoDelay = true;
                    int peerId = Interlocked.Increment(ref nextPeerId);
                    PeerConnection peer = new PeerConnection(client);
                    if (!clients.TryAdd(peerId, peer)) { peer.Close(); continue; }
                    _ = Task.Run(() => ReceiveLoopAsync(peerId, peer));
                    incoming.Enqueue(new HostMessage(peerId, null, true, false, client.Client.RemoteEndPoint.ToString()));
                    client = null;
                }
                catch (ObjectDisposedException) { break; }
                catch (SocketException) { if (shutdown.IsCancellationRequested) break; }
                catch { if (client != null) client.Close(); }
            }
        }

        private async Task ReceiveLoopAsync(int peerId, PeerConnection peer)
        {
            try
            {
                NetworkStream stream = peer.Client.GetStream();
                while (!shutdown.IsCancellationRequested)
                {
                    string payload = await PacketFraming.ReadAsync(stream, shutdown.Token).ConfigureAwait(false);
                    incoming.Enqueue(new HostMessage(peerId, payload, false, false, null));
                }
            }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) { }
            catch (IOException) { }
            catch (SocketException) { }
            finally
            {
                PeerConnection ignored;
                clients.TryRemove(peerId, out ignored);
                peer.Close();
                incoming.Enqueue(new HostMessage(peerId, null, false, true, null));
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            shutdown.Cancel();
            listener.Stop();
            foreach (KeyValuePair<int, PeerConnection> entry in clients)
                entry.Value.Close();
            clients.Clear();
            // The cancellation source is intentionally retained until worker loops have unwound.
        }

        private sealed class PeerConnection
        {
            public readonly TcpClient Client;
            public readonly SemaphoreSlim SendLock = new SemaphoreSlim(1, 1);
            private int closed;

            public PeerConnection(TcpClient client) { Client = client; }
            public bool IsClosed { get { return Volatile.Read(ref closed) != 0; } }

            public void Close()
            {
                if (Interlocked.Exchange(ref closed, 1) != 0) return;
                try { Client.Close(); } catch { }
            }
        }
    }

    public sealed class HostMessage
    {
        public int PeerId { get; private set; }
        public string Payload { get; private set; }
        public bool Connected { get; private set; }
        public bool Disconnected { get; private set; }
        public string RemoteAddress { get; private set; }

        public HostMessage(int peerId, string payload, bool connected, bool disconnected = false, string remoteAddress = null)
        {
            PeerId = peerId;
            Payload = payload;
            Connected = connected;
            Disconnected = disconnected;
            RemoteAddress = remoteAddress;
        }
    }
}