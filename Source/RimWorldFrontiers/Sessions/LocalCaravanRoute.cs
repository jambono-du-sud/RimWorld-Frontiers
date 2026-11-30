using Verse;

namespace RimWorldFrontiers.Sessions
{
    public sealed class LocalCaravanRoute : IExposable
    {
        public string CaravanLoadId;
        public string TargetPlayerId;
        public int TargetTile = -1;
        public string TargetColonyName;
        public string RouteVisitId;
        public bool Arrived;

        public void ExposeData()
        {
            Scribe_Values.Look(ref CaravanLoadId, "caravanLoadId");
            Scribe_Values.Look(ref TargetPlayerId, "targetPlayerId");
            Scribe_Values.Look(ref TargetTile, "targetTile", -1);
            Scribe_Values.Look(ref TargetColonyName, "targetColonyName");
            Scribe_Values.Look(ref RouteVisitId, "routeVisitId");
            Scribe_Values.Look(ref Arrived, "arrived", false);
        }
    }
}