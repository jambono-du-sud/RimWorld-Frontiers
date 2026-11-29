using Verse;
using RimWorld.Planet;

namespace RimWorldFrontiers.Sessions
{
    // A non-map world object: it renders a remote player's colony on the planet
    // without generating a fake local map or pretending that its pawns are local.
    public sealed class RemoteColonyMarker : WorldObject
    {
        public string PlayerId;
        public string PlayerName;
        public string ColonyName;
        public int FreeColonists;

        public override string Label
        {
            get
            {
                string colony = string.IsNullOrEmpty(ColonyName) ? "Colonie" : ColonyName;
                string player = string.IsNullOrEmpty(PlayerName) ? "Joueur distant" : PlayerName;
                return colony + " (" + player + ")";
            }
        }

        public override bool HasName { get { return true; } }

        public override string GetInspectString()
        {
            return "Colonie multijoueur distante\n" +
                "Joueur : " + (PlayerName ?? "inconnu") + "\n" +
                "Tuile : " + Tile + "\n" +
                "Colons libres : " + FreeColonists;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref PlayerId, "frontiersPlayerId");
            Scribe_Values.Look(ref PlayerName, "frontiersPlayerName");
            Scribe_Values.Look(ref ColonyName, "frontiersColonyName");
            Scribe_Values.Look(ref FreeColonists, "frontiersFreeColonists");
        }
    }
}