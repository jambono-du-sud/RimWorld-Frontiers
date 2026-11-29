using Verse;

namespace RimWorldFrontiers.Sessions
{
    public sealed class LocalTradeEscrow : IExposable
    {
        public string RequestId;
        public string TargetPlayerId;
        public int SourceMapId = -1;
        public string Payload;

        public void ExposeData()
        {
            Scribe_Values.Look(ref RequestId, "requestId");
            Scribe_Values.Look(ref TargetPlayerId, "targetPlayerId");
            Scribe_Values.Look(ref SourceMapId, "sourceMapId", -1);
            Scribe_Values.Look(ref Payload, "payload");
        }
    }

    public sealed class TradeTransferRecord : IExposable
    {
        public string RequestId;
        public string ActorPlayerId;
        public string TargetPlayerId;
        public string Payload;
        public string State;

        public void ExposeData()
        {
            Scribe_Values.Look(ref RequestId, "requestId");
            Scribe_Values.Look(ref ActorPlayerId, "actorPlayerId");
            Scribe_Values.Look(ref TargetPlayerId, "targetPlayerId");
            Scribe_Values.Look(ref Payload, "payload");
            Scribe_Values.Look(ref State, "state");
        }
    }
}
