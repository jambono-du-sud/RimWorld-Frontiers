using Verse;
using RimWorld.Planet;

namespace RimWorldFrontiers.Sessions
{
    // Remote visual proxy only: the owning player keeps and simulates the real vanilla Caravan.
    public sealed class RemoteCaravanMarker : WorldObject
    {
        public string RouteId;
        public string OwnerPlayerId;
        public string OwnerName;
        public string CaravanLabel;
        public string TargetColonyName;
        public int PawnCount;
        public bool Moving;
        public bool Arrived;

        public override string Label
        {
            get
            {
                string state = Arrived ? "arrivée" : (Moving ? "en route" : "à l'arrêt");
                return (CaravanLabel ?? "Caravane distante") + " (" + state + ")";
            }
        }

        public override bool HasName { get { return true; } }

        public override string GetInspectString()
        {
            return "Caravane multijoueur distante\n" +
                "Propriétaire : " + (OwnerName ?? "inconnu") + "\n" +
                "Destination : " + (TargetColonyName ?? "inconnue") + "\n" +
                "Pions : " + PawnCount + "\n" +
                "État : " + (Arrived ? "arrivée" : (Moving ? "en route" : "à l'arrêt"));
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref RouteId, "frontiersRouteId");
            Scribe_Values.Look(ref OwnerPlayerId, "frontiersOwnerPlayerId");
            Scribe_Values.Look(ref OwnerName, "frontiersOwnerName");
            Scribe_Values.Look(ref CaravanLabel, "frontiersCaravanLabel");
            Scribe_Values.Look(ref TargetColonyName, "frontiersTargetColonyName");
            Scribe_Values.Look(ref PawnCount, "frontiersPawnCount");
            Scribe_Values.Look(ref Moving, "frontiersMoving");
            Scribe_Values.Look(ref Arrived, "frontiersArrived");
        }
    }
}