using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace RimWorldFrontiers.Networking
{
    internal static class PacketFraming
    {
        public const int MaxPayloadBytes = 1024 * 1024;

        public static async Task WriteAsync(NetworkStream stream, string payload, CancellationToken token)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            if (payload == null) throw new ArgumentNullException(nameof(payload));
            byte[] body = Encoding.UTF8.GetBytes(payload);
            if (body.Length == 0 || body.Length > MaxPayloadBytes)
                throw new InvalidDataException("Payload size is outside the permitted range.");
            byte[] header = BitConverter.GetBytes(body.Length);
            await stream.WriteAsync(header, 0, header.Length, token).ConfigureAwait(false);
            await stream.WriteAsync(body, 0, body.Length, token).ConfigureAwait(false);
            await stream.FlushAsync(token).ConfigureAwait(false);
        }

        public static async Task<string> ReadAsync(NetworkStream stream, CancellationToken token)
        {
            byte[] header = new byte[4];
            await ReadExactlyAsync(stream, header, 0, header.Length, token).ConfigureAwait(false);
            int length = BitConverter.ToInt32(header, 0);
            if (length <= 0 || length > MaxPayloadBytes)
                throw new InvalidDataException("Received an invalid payload length.");
            byte[] body = new byte[length];
            await ReadExactlyAsync(stream, body, 0, body.Length, token).ConfigureAwait(false);
            return new UTF8Encoding(false, true).GetString(body);
        }

        private static async Task ReadExactlyAsync(NetworkStream stream, byte[] buffer, int offset, int count, CancellationToken token)
        {
            while (count > 0)
            {
                int read = await stream.ReadAsync(buffer, offset, count, token).ConfigureAwait(false);
                if (read == 0) throw new EndOfStreamException("Remote peer closed the connection.");
                offset += read;
                count -= read;
            }
        }
    }
}