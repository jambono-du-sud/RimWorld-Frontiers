using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace RimWorldFrontiers.Networking
{
    [DataContract]
    public sealed class ColonyPresence
    {
        [DataMember(Order = 1)] public string PlayerId { get; set; }
        [DataMember(Order = 2)] public string PlayerName { get; set; }
        [DataMember(Order = 3)] public string ColonyName { get; set; }
        [DataMember(Order = 4)] public int Tile { get; set; }
        [DataMember(Order = 5)] public int MapTileCount { get; set; }
        [DataMember(Order = 6)] public string WorldSeed { get; set; }
        [DataMember(Order = 7)] public long LastSeenUtcTicks { get; set; }
    }

    [DataContract]
    public sealed class WorldSnapshot
    {
        [DataMember(Order = 1)] public string SessionId { get; set; }
        [DataMember(Order = 2)] public string WorldSeed { get; set; }
        [DataMember(Order = 3)] public int TileCount { get; set; }
        [DataMember(Order = 4)] public long Revision { get; set; }
        [DataMember(Order = 5)] public List<ColonyPresence> Colonies { get; set; }

        public WorldSnapshot()
        {
            Colonies = new List<ColonyPresence>();
        }
    }

    [DataContract]
    public sealed class ActionRequest
    {
        [DataMember(Order = 1)] public string RequestId { get; set; }
        [DataMember(Order = 2)] public string Kind { get; set; }
        [DataMember(Order = 3)] public string TargetPlayerId { get; set; }
        [DataMember(Order = 4)] public string Payload { get; set; }
    }

    [DataContract]
    public sealed class ActionResult
    {
        [DataMember(Order = 1)] public string RequestId { get; set; }
        [DataMember(Order = 2)] public bool Accepted { get; set; }
        [DataMember(Order = 3)] public string State { get; set; }
        [DataMember(Order = 4)] public string Reason { get; set; }
        [DataMember(Order = 5)] public long AuthoritySequence { get; set; }
    }

    public static class SessionPayloadCodec
    {
        public static string Serialize<T>(T value)
        {
            DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(T));
            using (MemoryStream stream = new MemoryStream())
            {
                serializer.WriteObject(stream, value);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        public static T Deserialize<T>(string json)
        {
            if (string.IsNullOrEmpty(json)) throw new InvalidDataException("Session payload is empty.");
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            if (bytes.Length > PacketFraming.MaxPayloadBytes) throw new InvalidDataException("Session payload is too large.");
            DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(T));
            using (MemoryStream stream = new MemoryStream(bytes))
                return (T)serializer.ReadObject(stream);
        }
    }
}