using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimWorldFrontiers.Sessions
{
    // Stable mapping between a LAN player identity and the native world entities
    // representing that player in each participant's local copy of the shared world.
    public sealed class RemotePlayerRecord : IExposable
    {
        public string PlayerId;
        public string PlayerName;
        public Faction Faction;
        public Settlement Settlement;

        public void ExposeData()
        {
            Scribe_Values.Look(ref PlayerId, "playerId");
            Scribe_Values.Look(ref PlayerName, "playerName");
            Scribe_References.Look(ref Faction, "faction");
            Scribe_References.Look(ref Settlement, "settlement");
        }
    }
}
