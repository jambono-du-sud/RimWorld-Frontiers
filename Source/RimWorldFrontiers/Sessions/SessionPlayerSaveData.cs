using Verse;

namespace RimWorldFrontiers.Sessions
{
    public sealed class SessionPlayerSaveData : IExposable
    {
        public string PlayerId;
        public string PlayerName;
        public string ReconnectToken;

        public void ExposeData()
        {
            Scribe_Values.Look(ref PlayerId, "playerId");
            Scribe_Values.Look(ref PlayerName, "playerName");
            Scribe_Values.Look(ref ReconnectToken, "reconnectToken");
        }
    }
}