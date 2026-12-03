using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using Verse;

namespace RimWorldFrontiers.Networking
{
    [DataContract]
    public sealed class SessionPausePayload
    {
        [DataMember(Order = 1)] public string PlayerName;
        [DataMember(Order = 2)] public int RemainingSeconds;
    }

    [DataContract]
    public sealed class ColonyPresence : IExposable
    {
        [DataMember(Order = 1)] public string PlayerId;
        [DataMember(Order = 2)] public string PlayerName;
        [DataMember(Order = 3)] public string ColonyName;
        [DataMember(Order = 4)] public int Tile;
        [DataMember(Order = 5)] public int MapTileCount;
        [DataMember(Order = 6)] public string WorldSeed;
        [DataMember(Order = 7)] public long LastSeenUtcTicks;
        [DataMember(Order = 8)] public string WorldFingerprint;
        [DataMember(Order = 9)] public int FreeColonists;

        public void ExposeData()
        {
            Scribe_Values.Look(ref PlayerId, "playerId");
            Scribe_Values.Look(ref PlayerName, "playerName");
            Scribe_Values.Look(ref ColonyName, "colonyName");
            Scribe_Values.Look(ref Tile, "tile", -1);
            Scribe_Values.Look(ref MapTileCount, "mapTileCount");
            Scribe_Values.Look(ref WorldSeed, "worldSeed");
            Scribe_Values.Look(ref LastSeenUtcTicks, "lastSeenUtcTicks");
            Scribe_Values.Look(ref WorldFingerprint, "worldFingerprint");
            Scribe_Values.Look(ref FreeColonists, "freeColonists");
        }
    }

    [DataContract]
    public sealed class WorldSnapshot
    {
        [DataMember(Order = 1)] public string SessionId { get; set; }
        [DataMember(Order = 2)] public string WorldSeed { get; set; }
        [DataMember(Order = 3)] public int TileCount { get; set; }
        [DataMember(Order = 4)] public long Revision { get; set; }
        [DataMember(Order = 5)] public List<ColonyPresence> Colonies { get; set; }
        [DataMember(Order = 6)] public string WorldFingerprint { get; set; }

        public WorldSnapshot() { Colonies = new List<ColonyPresence>(); }
    }

    [DataContract]
    public sealed class TradeItemStack
    {
        [DataMember(Order = 1)] public string DefName { get; set; }
        [DataMember(Order = 2)] public string StuffDefName { get; set; }
        [DataMember(Order = 3)] public int Count { get; set; }
        [DataMember(Order = 4)] public int Quality { get; set; }
        [DataMember(Order = 5)] public int HitPoints { get; set; }
    }

    [DataContract]
    public sealed class TradeOfferPayload
    {
        [DataMember(Order = 1)] public List<TradeItemStack> Items { get; set; }
        public TradeOfferPayload() { Items = new List<TradeItemStack>(); }
    }

    [DataContract]
    public sealed class TradeDeliveryPacket
    {
        [DataMember(Order = 1)] public string RequestId { get; set; }
        [DataMember(Order = 2)] public string Payload { get; set; }
    }

    [DataContract]
    public sealed class TradeDeliveryAck
    {
        [DataMember(Order = 1)] public string RequestId { get; set; }
        [DataMember(Order = 2)] public bool Success { get; set; }
        [DataMember(Order = 3)] public string Reason { get; set; }
    }

    [DataContract]
    public sealed class ActionRequest
    {
        [DataMember(Order = 1)] public string RequestId { get; set; }
        [DataMember(Order = 2)] public string Kind { get; set; }
        [DataMember(Order = 3)] public string TargetPlayerId { get; set; }
        [DataMember(Order = 4)] public string Payload { get; set; }
        [DataMember(Order = 5)] public bool IsResponse { get; set; }
        [DataMember(Order = 6)] public bool Accept { get; set; }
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