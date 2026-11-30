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

## Implemented in the caravan-route milestone

- A player can select one of their existing vanilla RimWorld caravans and assign a remote player's colony as its destination.
- The selected object remains a real vanilla Caravan on its owner's save. RimWorld's own world path follower controls movement, travel time, caravan pawns, and inventory.
- The route destination is persisted in the Frontiers GameComponent and the caravan's current tile, label, pawn count, movement state, owner, and destination are sent through the host's world snapshot.
- Other players see a remote caravan world marker that follows the authoritative owner's reported position. The destination player sees a persistent arrival state in the Frontiers tab.
- The host validates that the target colony exists and derives its destination tile from the registered colony presence; clients cannot choose an arbitrary target tile.
- No attack, raid, map-entry, or combat arrival action is registered.

## Current limitations of the caravan-route milestone

- Remote markers are visual/network proxies. The caravan's actual pawns, animals, cargo, needs, and path follower remain simulated only by its owner. This is intentional because each player currently has a separate local save/map.
- The arrival state is shown in the Frontiers tab; an interactive invitation/accept/refuse dialog and transfer of the visiting caravan's actual roster/cargo are not yet implemented.
- Caravan movement is synchronized on the existing colony-presence heartbeat (10 seconds), not every world tick.

## Next implementation stages

1. On arrival, notify the target player with an invitation and present the visitor's actual caravan roster and cargo through a safe, serialized manifest. If a participant disconnects, use the global five-minute session pause/reconnect policy.
2. Build the two-sided Frontiers trade window on vanilla trade valuation and item transfer rules. Any change to either side's offer increments the revision and clears both confirmations. The host commits only when both participants have confirmed the same revision.
3. Calculate each side's balance with vanilla market values and the active negotiator's social trade-price improvement. Display who benefits from the difference.
4. Check caravan mass capacity before commit; cancel atomically if purchases cannot be carried. Deposit recipient goods into valid storage cells, falling back to ground placement when no storage accepts them.
5. Add pawn/animal transfer only after the item transaction is stable, with a second explicit confirmation for colonists.

## Implemented in the arrival-invitation milestone

- The caravan presence packet now carries a bounded, serializable manifest of ordinary caravan goods and labels for caravan pawns/animals.
- When the host confirms that a caravan is stopped on the destination colony tile, it creates one persistent invitation for the destination player.
- The destination player receives a modal invitation with the caravan owner, pawn/animal roster, and cargo summary, and can accept or refuse.
- Acceptance opens a caravan trade window for both participants. Each participant can send a resource-transfer proposal through the existing escrow, recipient acceptance, delivery acknowledgement, and rollback flow.
- Invitation IDs are persisted by the host to avoid repeatedly prompting for the same arrival after a save/reload.
- No raid, attack, combat arrival, or pawn/animal transfer is enabled.

## Remaining trade limitations

- Offers in this milestone are independent one-way resource transfers; this is not yet a single jointly negotiated trade contract.
- The cargo manifest is informational. Actual caravan inventory is not yet escrowed or exchanged, and the window's transfer proposal currently reserves goods from the player's colony map.
- Vanilla social trade pricing, silver-plus-barter balance, caravan mass-capacity validation, offer revisions, and mutual final confirmation are still pending.
- Colonist/animal transfer remains disabled and requires a separate confirmation design.

## Current implementation branch

The inventory gift picker and the host-validated gift escrow/delivery path are present in PR #6. PR #6 also includes its prerequisite session-pause and colony-identity branches in its diff against `main`; merge the prerequisite PRs in order and rebase/re-target before final integration.
