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
        private readonly ConcurrentDictionary<int, TcpClient> clients = new ConcurrentDictionary<int, TcpClient>();
        private readonly ConcurrentQueue<HostMessage> incoming = new ConcurrentQueue<HostMessage>();
        private int nextPeerId;
        private Task acceptTask;

        public HostServer(IPAddress bindAddress, int port)
        {
            if (bindAddress == null) throw new ArgumentNullException(nameof(bindAddress));
            if (port < 1 || port > 65535) throw new ArgumentOutOfRangeException(nameof(port));
            listener = new TcpListener(bindAddress, port);
        }

        public void Start()
        {
            if (acceptTask != null) throw new InvalidOperationException("Host is already started.");
            listener.Start();
            acceptTask = Task.Run((Func<Task>)AcceptLoopAsync);
        }

        public bool TryDequeue(out HostMessage message) { return incoming.TryDequeue(out message); }

        public async Task SendToAsync(int peerId, string payload, CancellationToken token)
        {
            TcpClient client;
            if (!clients.TryGetValue(peerId, out client))
                throw new InvalidOperationException("Peer is no longer connected.");
            using (CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(token, shutdown.Token))
                await PacketFraming.WriteAsync(client.GetStream(), payload, linked.Token).ConfigureAwait(false);
        }

        public async Task BroadcastAsync(string payload, CancellationToken token)
        {
            List<Task> sends = new List<Task>();
            foreach (KeyValuePair<int, TcpClient> entry in clients)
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
                    if (!clients.TryAdd(peerId, client)) { client.Close(); continue; }
                    Task.Run(() => ReceiveLoopAsync(peerId, client));
                    incoming.Enqueue(new HostMessage(peerId, null, true));
                }
                catch (ObjectDisposedException) { break; }
                catch (SocketException) { if (shutdown.IsCancellationRequested) break; }
                catch { if (client != null) client.Close(); }
            }
        }

        private async Task ReceiveLoopAsync(int peerId, TcpClient client)
        {
            try
            {
                NetworkStream stream = client.GetStream();
                while (!shutdown.IsCancellationRequested)
                {
                    string payload = await PacketFraming.ReadAsync(stream, shutdown.Token).ConfigureAwait(false);
                    incoming.Enqueue(new HostMessage(peerId, payload, false));
                }
            }
            catch (OperationCanceledException) { }
            catch (IOException) { }
            catch (SocketException) { }
            finally
            {
                TcpClient ignored;
                clients.TryRemove(peerId, out ignored);
                client.Close();
                incoming.Enqueue(new HostMessage(peerId, null, false, true));
            }
        }

        public void Dispose()
        {
            if (shutdown.IsCancellationRequested) return;
            shutdown.Cancel();
            listener.Stop();
            foreach (KeyValuePair<int, TcpClient> entry in clients) entry.Value.Close();
            clients.Clear();
            shutdown.Dispose();
        }
    }

    public sealed class HostMessage
    {
        public int PeerId { get; private set; }
        public string Payload { get; private set; }
        public bool Connected { get; private set; }
        public bool Disconnected { get; private set; }

        public HostMessage(int peerId, string payload, bool connected, bool disconnected = false)
        {
            PeerId = peerId;
            Payload = payload;
            Connected = connected;
            Disconnected = disconnected;
        }
    }
}