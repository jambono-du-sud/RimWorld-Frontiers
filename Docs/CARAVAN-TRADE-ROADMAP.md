# Caravan, trade and gift implementation scope

This branch starts the caravan commerce work without implementing raids or attacks.

## Implemented in this milestone

- A player can open a gift picker for a remote colony.
- The picker enumerates items currently present on the sender's active colony map and lets the sender choose quantities.
- Sending a gift reserves the selected stacks in a local escrow. If the request is rejected or cannot be delivered, the sender's escrow attempts to restore the items.
- The host validates the gift manifest and asks the recipient to accept or refuse it.
- Accepted gifts are delivered through the existing host-authorized, acknowledged transfer pipeline. Delivery is idempotent by request ID and persisted for recovery.
- Raid requests are not exposed in the UI and are rejected by the host action authority.

## Important limits of the first milestone

The current gift pipeline is an inventory transfer between online players; it is not yet a physical caravan travelling on the world map. The target colony's storage-zone placement, animals/pawns, silver valuation, two-sided trade negotiation, caravan carrying-capacity checks, and offline arrival queue are not implemented yet.

## Next implementation stages

1. Introduce a persisted Frontiers caravan manifest linked to a real vanilla Caravan and a destination colony marker. The host replicates departure, route, arrival, and ownership metadata; no raid/attack arrival action is registered.
2. On arrival, notify the target player and present the visitor's caravan roster and cargo. If a participant disconnects, use the global five-minute session pause/reconnect policy.
3. Build the two-sided Frontiers trade window on vanilla trade valuation and item transfer rules. Any change to either side's offer increments the revision and clears both confirmations. The host commits only when both participants have confirmed the same revision.
4. Calculate each side's balance with vanilla market values and the active negotiator's social trade-price improvement. Display who benefits from the difference.
5. Check caravan mass capacity before commit; cancel atomically if purchases cannot be carried. Deposit recipient goods into valid storage cells, falling back to ground placement when no storage accepts them.
6. Add pawn/animal transfer only after the item transaction is stable, with a second explicit confirmation for colonists.

This staged approach avoids pretending that a local inventory transfer is already a shared-world caravan visit.


## Current implementation branch

The inventory gift picker and the host-validated gift escrow/delivery path are present in PR #6. PR #6 also includes its prerequisite session-pause and colony-identity branches in its diff against `main`; merge the prerequisite PRs in order and rebase/re-target before final integration.
