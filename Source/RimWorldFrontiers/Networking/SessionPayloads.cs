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
        [DataMember(Order = 10)] public List<FrontiersCaravanPresence> Caravans;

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
            Scribe_Collections.Look(ref Caravans, "frontiersCaravans", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && Caravans == null) Caravans = new List<FrontiersCaravanPresence>();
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
        [DataMember(Order = 7)] public List<FrontiersCaravanPresence> Caravans { get; set; }

        public WorldSnapshot() { Colonies = new List<ColonyPresence>(); Caravans = new List<FrontiersCaravanPresence>(); }
    }

    [DataContract]
    public sealed class FrontiersCaravanPresence : IExposable
    {
        [DataMember(Order = 1)] public string CaravanId;
        [DataMember(Order = 2)] public string OwnerPlayerId;
        [DataMember(Order = 3)] public string OwnerName;
        [DataMember(Order = 4)] public string CaravanLabel;
        [DataMember(Order = 5)] public int Tile;
        [DataMember(Order = 6)] public int TargetTile;
        [DataMember(Order = 7)] public string TargetPlayerId;
        [DataMember(Order = 8)] public string TargetColonyName;
        [DataMember(Order = 9)] public int PawnCount;
        [DataMember(Order = 10)] public bool Moving;
        [DataMember(Order = 11)] public bool Arrived;
        [DataMember(Order = 12)] public List<TradeItemStack> Cargo;
        [DataMember(Order = 13)] public List<string> PawnLabels;
        [DataMember(Order = 14)] public string RouteVisitId;
        public string RouteId { get { return (OwnerPlayerId ?? string.Empty) + ":" + (CaravanId ?? string.Empty) + ":" + (string.IsNullOrEmpty(RouteVisitId) ? "legacy" : RouteVisitId); } }
        public void ExposeData()
        {
            Scribe_Values.Look(ref CaravanId, "caravanId");
            Scribe_Values.Look(ref OwnerPlayerId, "ownerPlayerId");
            Scribe_Values.Look(ref OwnerName, "ownerName");
            Scribe_Values.Look(ref CaravanLabel, "caravanLabel");
            Scribe_Values.Look(ref Tile, "tile", -1);
            Scribe_Values.Look(ref TargetTile, "targetTile", -1);
            Scribe_Values.Look(ref TargetPlayerId, "targetPlayerId");
            Scribe_Values.Look(ref TargetColonyName, "targetColonyName");
            Scribe_Values.Look(ref PawnCount, "pawnCount");
            Scribe_Values.Look(ref Moving, "moving");
            Scribe_Values.Look(ref Arrived, "arrived");
            Scribe_Collections.Look(ref Cargo, "cargo", LookMode.Deep);
            Scribe_Collections.Look(ref PawnLabels, "pawnLabels", LookMode.Value);
            Scribe_Values.Look(ref RouteVisitId, "routeVisitId");
            if (Scribe.mode == LoadSaveMode.PostLoadInit) { if (Cargo == null) Cargo = new List<TradeItemStack>(); if (PawnLabels == null) PawnLabels = new List<string>(); }
        }
    }
    [DataContract]
    public sealed class CaravanTradeInvitePayload
    {
        [DataMember(Order = 1)] public string RequestId { get; set; }
        [DataMember(Order = 2)] public string OwnerPlayerId { get; set; }
        [DataMember(Order = 3)] public string TargetPlayerId { get; set; }
        [DataMember(Order = 4)] public FrontiersCaravanPresence Manifest { get; set; }
    }

    [DataContract]
    public sealed class TradeItemStack : IExposable
    {
        [DataMember(Order = 1)] public string DefName { get; set; }
        [DataMember(Order = 2)] public string StuffDefName { get; set; }
        [DataMember(Order = 3)] public int Count { get; set; }
        [DataMember(Order = 4)] public int Quality { get; set; }
        [DataMember(Order = 5)] public int HitPoints { get; set; }

        public void ExposeData()
        {
            string defName = DefName, stuffDefName = StuffDefName;
            int count = Count, quality = Quality, hitPoints = HitPoints;
            Scribe_Values.Look(ref defName, "defName");
            Scribe_Values.Look(ref stuffDefName, "stuffDefName");
            Scribe_Values.Look(ref count, "count");
            Scribe_Values.Look(ref quality, "quality", -1);
            Scribe_Values.Look(ref hitPoints, "hitPoints");
            DefName = defName; StuffDefName = stuffDefName;
            Count = count; Quality = quality; HitPoints = hitPoints;
        }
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