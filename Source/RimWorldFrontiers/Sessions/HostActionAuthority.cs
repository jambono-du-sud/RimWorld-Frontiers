using System;
using System.Collections.Generic;
using RimWorldFrontiers.Networking;
using Verse;

namespace RimWorldFrontiers.Sessions
{
    // Deterministic host-side state machine for cross-colony requests.
    // It does not simulate RimWorld pawns or transfer items by itself.
    public sealed class HostActionAuthority
    {
        private readonly Dictionary<string, ActionResult> completed = new Dictionary<string, ActionResult>();
        private readonly Dictionary<string, PendingAction> pending = new Dictionary<string, PendingAction>();
        private long sequence;
        private List<PendingAction> serializedPending = new List<PendingAction>();

        public ActionResult Submit(string actorPlayerId, ActionRequest request, ISet<string> knownPlayers)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.RequestId))
                return Reject(request == null ? null : request.RequestId, "Invalid request.");
            ActionResult cached;
            if (completed.TryGetValue(request.RequestId, out cached)) return cached;
            if (pending.ContainsKey(request.RequestId))
                return Reject(request.RequestId, "Request is already pending.");
            if (string.IsNullOrWhiteSpace(actorPlayerId) || !knownPlayers.Contains(actorPlayerId))
                return Reject(request.RequestId, "Unknown player.");
            if (string.IsNullOrWhiteSpace(request.TargetPlayerId) || !knownPlayers.Contains(request.TargetPlayerId))
                return Reject(request.RequestId, "Unknown target player.");
            if (actorPlayerId == request.TargetPlayerId)
                return Reject(request.RequestId, "A player cannot target their own colony.");

            string kind = request.Kind ?? string.Empty;
            if (kind != "trade_offer" && kind != "gift_offer" && kind != "caravan_invite" && kind != "prisoner_transfer" && kind != "diplomacy" && kind != "aid_request")
                return Reject(request.RequestId, "Unsupported cross-colony action.");

            PendingAction action = new PendingAction
            {
                RequestId = request.RequestId,
                Actor = actorPlayerId,
                Target = request.TargetPlayerId,
                Kind = kind,
                Payload = request.Payload ?? string.Empty,
                State = "pending"
            };
            pending.Add(action.RequestId, action);
            ActionResult result = new ActionResult
            {
                RequestId = action.RequestId,
                Accepted = true,
                State = action.State,
                AuthoritySequence = ++sequence,
                Reason = "Validated by host; game-world effects require the RimWorld integration layer."
            };

            return result;
        }

        public IList<ActionRequest> GetPendingForTarget(string targetPlayerId)
        {
            List<ActionRequest> result = new List<ActionRequest>();
            foreach (PendingAction action in pending.Values)
                if (action.Target == targetPlayerId)
                    result.Add(new ActionRequest { RequestId = action.RequestId, TargetPlayerId = action.Target, Kind = action.Kind, Payload = action.Payload });
            return result.AsReadOnly();
        }

        public void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                serializedPending.Clear();
                foreach (PendingAction action in pending.Values) serializedPending.Add(action);
            }
            Scribe_Values.Look(ref sequence, "frontiersActionSequence", 0L);
            Scribe_Collections.Look(ref serializedPending, "frontiersPendingActions", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                pending.Clear();
                if (serializedPending != null)
                    for (int i = 0; i < serializedPending.Count; i++)
                        if (serializedPending[i] != null && !string.IsNullOrEmpty(serializedPending[i].RequestId))
                            pending[serializedPending[i].RequestId] = serializedPending[i];
                if (serializedPending == null) serializedPending = new List<PendingAction>();
            }
        }

        public bool TryGetPendingRequest(string requestId, out ActionRequest request)
        {
            PendingAction action;
            if (pending.TryGetValue(requestId, out action))
            {
                request = new ActionRequest
                {
                    RequestId = action.RequestId,
                    TargetPlayerId = action.Target,
                    Kind = action.Kind,
                    Payload = action.Payload
                };
                return true;
            }
            request = null;
            return false;
        }

        public bool TryGetParticipants(string requestId, out string actorPlayerId, out string targetPlayerId)
        {
            PendingAction action;
            if (pending.TryGetValue(requestId, out action))
            {
                actorPlayerId = action.Actor;
                targetPlayerId = action.Target;
                return true;
            }
            actorPlayerId = null;
            targetPlayerId = null;
            return false;
        }

        public ActionResult Respond(string requestId, string responderPlayerId, bool accept)
        {
            PendingAction action;
            if (!pending.TryGetValue(requestId, out action)) return Reject(requestId, "Pending action not found.");
            if (responderPlayerId != action.Target) return Reject(requestId, "Only the target player may respond.");
            action.State = accept ? (action.Kind == "raid_declare" ? "battle_pending" : "accepted") : "rejected";
            ActionResult result = new ActionResult
            {
                RequestId = requestId,
                Accepted = accept,
                State = action.State,
                AuthoritySequence = ++sequence,
                Reason = accept ? "Accepted by target; host must now apply and replicate the game effect." : "Rejected by target."
            };
            if (!accept || action.Kind != "raid_declare") completed[requestId] = result;
            if (!accept || action.Kind != "raid_declare") pending.Remove(requestId);
            return result;
        }

        public ActionResult ResolveBattle(string requestId, string hostPlayerId, string outcomePayload)
        {
            PendingAction action;
            if (!pending.TryGetValue(requestId, out action) || action.Kind != "raid_declare" || action.State != "battle_pending")
                return Reject(requestId, "No accepted raid battle is pending.");
            if (string.IsNullOrWhiteSpace(hostPlayerId)) return Reject(requestId, "Missing host authority.");
            action.State = "resolved";
            action.Payload = outcomePayload ?? string.Empty;
            ActionResult result = new ActionResult
            {
                RequestId = requestId,
                Accepted = true,
                State = "resolved",
                AuthoritySequence = ++sequence,
                Reason = "Battle outcome recorded; pawn, loot and prisoner reconciliation is still required."
            };
            completed[requestId] = result;
            pending.Remove(requestId);
            return result;
        }

        private ActionResult Reject(string id, string reason)
        {
            return new ActionResult { RequestId = id, Accepted = false, State = "rejected", Reason = reason, AuthoritySequence = sequence };
        }

        private sealed class PendingAction : IExposable
        {
            public string RequestId;
            public string Actor;
            public string Target;
            public string Kind;
            public string Payload;
            public string State;

            public void ExposeData()
            {
                Scribe_Values.Look(ref RequestId, "requestId");
                Scribe_Values.Look(ref Actor, "actor");
                Scribe_Values.Look(ref Target, "target");
                Scribe_Values.Look(ref Kind, "kind");
                Scribe_Values.Look(ref Payload, "payload");
                Scribe_Values.Look(ref State, "state");
            }
        }
    }
}