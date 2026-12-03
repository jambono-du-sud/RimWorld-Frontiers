using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace RimWorldFrontiers.Networking
{
    [DataContract]
    public sealed class ProtocolMessage
    {
        [DataMember(Order = 1)] public int Version { get; set; }
        [DataMember(Order = 2)] public string Type { get; set; }
        [DataMember(Order = 3)] public string MessageId { get; set; }
        [DataMember(Order = 4, EmitDefaultValue = false)] public string PlayerName { get; set; }
        [DataMember(Order = 5, EmitDefaultValue = false)] public string PlayerId { get; set; }
        [DataMember(Order = 6, EmitDefaultValue = false)] public string SessionId { get; set; }
        [DataMember(Order = 7, EmitDefaultValue = false)] public string Error { get; set; }
        [DataMember(Order = 8, EmitDefaultValue = false)] public string JsonData { get; set; }
        [DataMember(Order = 9, EmitDefaultValue = false)] public string ReconnectToken { get; set; }
    }

    public static class ProtocolCodec
    {
        public const int CurrentVersion = 1;
        public const int MaxPlayerNameLength = 24;

        public static string Serialize(ProtocolMessage message)
        {
            if (message == null) throw new ArgumentNullException(nameof(message));
            ValidateEnvelope(message, false);
            DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(ProtocolMessage));
            using (MemoryStream stream = new MemoryStream())
            {
                serializer.WriteObject(stream, message);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        public static ProtocolMessage Deserialize(string payload)
        {
            if (string.IsNullOrEmpty(payload)) throw new InvalidDataException("Protocol payload is empty.");
            byte[] bytes = Encoding.UTF8.GetBytes(payload);
            if (bytes.Length > PacketFraming.MaxPayloadBytes)
                throw new InvalidDataException("Protocol payload exceeds the transport limit.");

            DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(ProtocolMessage));
            using (MemoryStream stream = new MemoryStream(bytes))
            {
                ProtocolMessage message = serializer.ReadObject(stream) as ProtocolMessage;
                if (message == null) throw new InvalidDataException("Protocol message is missing.");
                ValidateEnvelope(message, true);
                return message;
            }
        }

        public static ProtocolMessage CreateHello(string playerName, string reconnectToken = null, string existingSessionId = null)
        {
            if (string.IsNullOrWhiteSpace(playerName)) throw new ArgumentException("Player name is required.", nameof(playerName));
            string normalized = playerName.Trim();
            if (normalized.Length > MaxPlayerNameLength) throw new ArgumentException("Player name is too long.", nameof(playerName));
            return new ProtocolMessage
            {
                Version = CurrentVersion,
                Type = "hello",
                MessageId = Guid.NewGuid().ToString("N"),
                PlayerName = normalized,
                ReconnectToken = reconnectToken,
                SessionId = existingSessionId
            };
        }

        private static void ValidateEnvelope(ProtocolMessage message, bool requireKnownType)
        {
            if (message.Version < 1) throw new InvalidDataException("Protocol version is invalid.");
            if (string.IsNullOrWhiteSpace(message.Type) || message.Type.Length > 32)
                throw new InvalidDataException("Protocol message type is invalid.");
            if (string.IsNullOrWhiteSpace(message.MessageId) || message.MessageId.Length > 64)
                throw new InvalidDataException("Protocol message ID is invalid.");
            if (requireKnownType && message.Type != "hello" && message.Type != "welcome" &&
                message.Type != "reject" && message.Type != "ping" && message.Type != "pong" &&
                message.Type != "colony_presence" && message.Type != "world_snapshot" &&
                message.Type != "action_request" && message.Type != "action_result" && message.Type != "world_mismatch" && message.Type != "action_incoming" && message.Type != "session_paused" &&
                message.Type != "session_resumed" && message.Type != "session_ending")
                throw new InvalidDataException("Unknown protocol message type.");
            if (message.PlayerName != null && message.PlayerName.Length > MaxPlayerNameLength)
                throw new InvalidDataException("Player name is too long.");
            if (message.JsonData != null && Encoding.UTF8.GetByteCount(message.JsonData) > PacketFraming.MaxPayloadBytes - 1024)
                throw new InvalidDataException("Protocol JSON data exceeds the transport limit.");
        }
    }
}