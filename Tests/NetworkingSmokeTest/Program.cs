using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using RimWorldFrontiers.Networking;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        HostServer host = null;
        LanClient first = null;
        LanClient second = null;
        LanClient reconnect = null;
        try
        {
            int port = ReservePort();
            host = new HostServer(IPAddress.Loopback, port);
            host.Start();

            first = new LanClient();
            second = new LanClient();
            await first.ConnectAsync("127.0.0.1", port, timeout.Token);
            await second.ConnectAsync("127.0.0.1", port, timeout.Token);

            List<int> peerIds = await WaitForConnectedPeers(host, 2, timeout.Token);
            await first.SendAsync("client-one:bonjour-équipe", timeout.Token);
            await second.SendAsync("client-two:hello", timeout.Token);

            await WaitForHostPayload(host, "client-one:bonjour-équipe", timeout.Token);
            await WaitForHostPayload(host, "client-two:hello", timeout.Token);

            await host.SendToAsync(peerIds[0], "private:first", timeout.Token);
            AssertEqual("private:first", await WaitForClientPayload(first, timeout.Token), "direct message to client one");
            await AssertNoClientPayload(second, TimeSpan.FromMilliseconds(250), timeout.Token);

            await host.BroadcastAsync("broadcast:session-ready", timeout.Token);
            AssertEqual("broadcast:session-ready", await WaitForClientPayload(first, timeout.Token), "broadcast to client one");
            AssertEqual("broadcast:session-ready", await WaitForClientPayload(second, timeout.Token), "broadcast to client two");

            first.Dispose();
            first = null;
            await WaitForDisconnectedPeer(host, peerIds[0], timeout.Token);

            reconnect = new LanClient();
            await reconnect.ConnectAsync("127.0.0.1", port, timeout.Token);
            List<int> reconnectedPeers = await WaitForConnectedPeers(host, 1, timeout.Token);
            await reconnect.SendAsync("client-one-reconnected:ok", timeout.Token);
            await WaitForHostPayload(host, "client-one-reconnected:ok", timeout.Token);

            Console.WriteLine("PASS: deux clients simultanés, messages entrants, envoi ciblé, broadcast, déconnexion et reconnexion.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL: " + ex);
            return 1;
        }
        finally
        {
            if (first != null) first.Dispose();
            if (second != null) second.Dispose();
            if (reconnect != null) reconnect.Dispose();
            if (host != null) host.Dispose();
            timeout.Dispose();
        }
    }

    private static int ReservePort()
    {
        TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static async Task<List<int>> WaitForConnectedPeers(HostServer host, int count, CancellationToken token)
    {
        List<int> ids = new List<int>();
        Stopwatch timer = Stopwatch.StartNew();
        while (timer.Elapsed < TimeSpan.FromSeconds(10) && ids.Count < count)
        {
            HostMessage message;
            while (host.TryDequeue(out message))
                if (message.Connected && !ids.Contains(message.PeerId)) ids.Add(message.PeerId);
            if (ids.Count < count) await Task.Delay(10, token);
        }
        if (ids.Count != count) throw new TimeoutException("Timed out waiting for " + count + " connected peer(s).");
        return ids;
    }

    private static async Task WaitForHostPayload(HostServer host, string expected, CancellationToken token)
    {
        Stopwatch timer = Stopwatch.StartNew();
        while (timer.Elapsed < TimeSpan.FromSeconds(10))
        {
            HostMessage message;
            while (host.TryDequeue(out message))
                if (!message.Connected && !message.Disconnected && message.Payload == expected) return;
            await Task.Delay(10, token);
        }
        throw new TimeoutException("Host did not receive payload: " + expected);
    }

    private static async Task WaitForDisconnectedPeer(HostServer host, int peerId, CancellationToken token)
    {
        Stopwatch timer = Stopwatch.StartNew();
        while (timer.Elapsed < TimeSpan.FromSeconds(10))
        {
            HostMessage message;
            while (host.TryDequeue(out message))
                if (message.PeerId == peerId && message.Disconnected) return;
            await Task.Delay(10, token);
        }
        throw new TimeoutException("Host did not observe peer disconnection.");
    }

    private static async Task<string> WaitForClientPayload(LanClient client, CancellationToken token)
    {
        Stopwatch timer = Stopwatch.StartNew();
        while (timer.Elapsed < TimeSpan.FromSeconds(10))
        {
            string payload;
            if (client.TryDequeue(out payload)) return payload;
            await Task.Delay(10, token);
        }
        throw new TimeoutException("Client did not receive a payload.");
    }

    private static async Task AssertNoClientPayload(LanClient client, TimeSpan duration, CancellationToken token)
    {
        Stopwatch timer = Stopwatch.StartNew();
        while (timer.Elapsed < duration)
        {
            string payload;
            if (client.TryDequeue(out payload))
                throw new InvalidOperationException("Unexpected payload received by the other client: " + payload);
            await Task.Delay(10, token);
        }
    }

    private static void AssertEqual(string expected, string actual, string description)
    {
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
            throw new InvalidOperationException(description + ": expected '" + expected + "', received '" + actual + "'.");
    }
}
