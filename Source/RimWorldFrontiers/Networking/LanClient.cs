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
        private readonly SemaphoreSlim sendLock = new SemaphoreSlim(1, 1);
        private Task receiveTask;
        private int disposed;
        private int connecting;
        private int receiveEnded;

        public bool IsConnected { get { return client.Connected && Volatile.Read(ref disposed) == 0 && Volatile.Read(ref receiveEnded) == 0; } }
        public bool HasDisconnected { get { return Volatile.Read(ref receiveEnded) != 0; } }

        public async Task ConnectAsync(string host, int port, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(host)) throw new ArgumentException("Host is required.", nameof(host));
            if (port < 1 || port > 65535) throw new ArgumentOutOfRangeException(nameof(port));
            if (Volatile.Read(ref disposed) != 0) throw new ObjectDisposedException(nameof(LanClient));
            if (Interlocked.CompareExchange(ref connecting, 1, 0) != 0)
                throw new InvalidOperationException("A connection attempt is already in progress.");
            try
            {
                token.ThrowIfCancellationRequested();
                Task connectTask = client.ConnectAsync(host, port);
                using (token.Register(() => { try { client.Close(); } catch { } }))
                {
                    await connectTask.ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                }
                client.NoDelay = true;
                receiveTask = Task.Run(() => ReceiveLoopAsync(shutdown.Token));
            }
            catch
            {
                client.Close();
                throw;
            }
        }

        public async Task SendAsync(string payload, CancellationToken token)
        {
            if (!client.Connected || Volatile.Read(ref disposed) != 0)
                throw new InvalidOperationException("Not connected to a host.");
            using (CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(token, shutdown.Token))
            {
                await sendLock.WaitAsync(linked.Token).ConfigureAwait(false);
                try
                {
                    if (!client.Connected) throw new IOException("Connection to host was lost.");
                    await PacketFraming.WriteAsync(client.GetStream(), payload, linked.Token).ConfigureAwait(false);
                }
                finally { sendLock.Release(); }
            }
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
            catch (ObjectDisposedException) { }
            catch (IOException) { }
            catch (SocketException) { }
            finally { Interlocked.Exchange(ref receiveEnded, 1); }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            shutdown.Cancel();
            client.Close();
            // Do not dispose synchronization primitives while async operations may still be unwinding.
        }
    }
}