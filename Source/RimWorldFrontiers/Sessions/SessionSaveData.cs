using System.Collections.Generic;
using Verse;

namespace RimWorldFrontiers.Sessions
{
    public sealed class SessionSaveData : IExposable
    {
        public string SessionId;
        public string PlayerId;
        public string ReconnectToken;
        public string PlayerName;
        public string WorldSeed;
        public int WorldTileCount;
        public int Port = 27855;
        public bool WasHost;
        public List<RemoteColonySaveData> Colonies = new List<RemoteColonySaveData>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref SessionId, "sessionId");
            Scribe_Values.Look(ref PlayerId, "playerId");
            Scribe_Values.Look(ref ReconnectToken, "reconnectToken");
            Scribe_Values.Look(ref PlayerName, "playerName");
            Scribe_Values.Look(ref WorldSeed, "worldSeed");
            Scribe_Values.Look(ref WorldTileCount, "worldTileCount");
            Scribe_Values.Look(ref Port, "port", 27855);
            Scribe_Values.Look(ref WasHost, "wasHost", false);
            Scribe_Collections.Look(ref Colonies, "remoteColonies", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && Colonies == null)
                Colonies = new List<RemoteColonySaveData>();
        }
    }

    public sealed class RemoteColonySaveData : IExposable
    {
        public string PlayerId;
        public string PlayerName;
        public string ColonyName;
        public int Tile = -1;
        public int TileCount;
        public string WorldSeed;

        public void ExposeData()
        {
            Scribe_Values.Look(ref PlayerId, "playerId");
            Scribe_Values.Look(ref PlayerName, "playerName");
            Scribe_Values.Look(ref ColonyName, "colonyName");
            Scribe_Values.Look(ref Tile, "tile", -1);
            Scribe_Values.Look(ref TileCount, "tileCount");
            Scribe_Values.Look(ref WorldSeed, "worldSeed");
        }
    }
}