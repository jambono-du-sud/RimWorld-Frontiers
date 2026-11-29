using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace RimWorldFrontiers.Networking
{
    public sealed class LanClient : IDisposable
    {
        private readonly TcpClient client = new TcpClient();
        private readonly CancellationTokenSource shutdown = new CancellationTokenSource();
        private readonly ConcurrentQueue<string> incoming = new ConcurrentQueue<string>();
        private Task receiveTask;

        public bool IsConnected { get { return client.Connected && !shutdown.IsCancellationRequested; } }

        public async Task ConnectAsync(string host, int port, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(host)) throw new ArgumentException("Host is required.", nameof(host));
            if (port < 1 || port > 65535) throw new ArgumentOutOfRangeException(nameof(port));
            token.ThrowIfCancellationRequested();
            await client.ConnectAsync(host, port).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            client.NoDelay = true;
            receiveTask = Task.Run(() => ReceiveLoopAsync(shutdown.Token));
        }

        public async Task SendAsync(string payload, CancellationToken token)
        {
            if (!client.Connected) throw new InvalidOperationException("Not connected to a host.");
            using (CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(token, shutdown.Token))
                await PacketFraming.WriteAsync(client.GetStream(), payload, linked.Token).ConfigureAwait(false);
        }

        public bool TryDequeue(out string payload) { return incoming.TryDequeue(out payload); }

        private async Task ReceiveLoopAsync(CancellationToken token)
        {
            try
            {
                NetworkStream stream = client.GetStream();
                while (!token.IsCancellationRequested)
                    incoming.Enqueue(await PacketFraming.ReadAsync(stream, token).ConfigureAwait(false));
            }
            catch (OperationCanceledException) { }
            catch (IOException) { }
            catch (SocketException) { }
        }

        public void Dispose()
        {
            if (shutdown.IsCancellationRequested) return;
            shutdown.Cancel();
            client.Close();
            shutdown.Dispose();
        }
    }
}