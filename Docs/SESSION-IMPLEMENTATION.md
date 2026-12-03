# Session implementation status

## User-facing session panel
The Frontiers LAN main tab is registered through a MainButtonDef. In a loaded game it exposes player display name and TCP port; start host listener on all local interfaces; join by LAN address and port; disconnect; restore saved host address/port; forget stale saved session credentials; list the current host snapshot of known colony presences; create trade, raid, diplomacy and prisoner-transfer proposals; and accept/reject incoming requests.

This is an in-game tab, not a standalone main-menu lobby. The host must load a world and start hosting from inside that save.

## Session handshake and reconnect
The client sends protocol-v1 hello with its player name and, when reconnecting, its saved session ID and reconnect token. The host validates the protocol, checks the session ID/token, prevents duplicate names and simultaneous use of one reconnect token, and returns a stable player ID plus reconnect token. The host persists player IDs/names/tokens and pending action proposals in the save. The client persists its own session ID/player ID/token and host address/port. On reconnect, pending requests addressed to that player are re-delivered.

TCP sockets are intentionally not serialized. After loading a save, the player must press Join again. The host must load its save and start hosting on the same session before clients reconnect. Explicit token expiry/rotation remains future work. Completed action-result history is not yet persisted.

## Colony presence and world markers
Every 600 game ticks, each peer sends its player ID, player name, colony label, map tile, world seed and world tile count. The host verifies seed and tile count against its own world, updates presence and broadcasts a snapshot. Clients store the snapshot and show colonies in the Frontiers tab.

The mod creates a persistent, selectable RemoteColonyMarker WorldObject at each remote player's tile. It uses a dedicated WorldObjectDef and does not create a fake local map. It is only a visual/session marker: it is not a native Settlement with a separate Faction, map, pawns, resources or simulation. The planet grid and world-generation settings are not transferred. All participants must manually load worlds generated with the same seed and compatible settings/mods.

## Cross-colony proposals
The host checks that actor and target are registered players, rejects self-targeting and unsupported action types, and tracks request IDs to prevent duplicate pending submissions. The target can accept or reject. Supported proposal kinds are trade_offer, raid_declare, diplomacy and prisoner_transfer.

An accepted proposal is not yet a game effect. Trade does not escrow or move items, diplomacy does not yet update native faction relations, raid acceptance does not create a synchronized map, and prisoner transfer does not yet serialize or move a Pawn. Those operations must be implemented transactionally and validated by the host.

## Next engineering requirements
1. Generate or load the exact host world on clients and validate scenario, DLC, world-gen settings and mod hashes.
2. Create distinct per-player Factions and native Settlement/map ownership.
3. Implement inventory escrow and atomic trade settlement.
4. Build a single-authority battle instance with tick/order/damage/death/loot replication.
5. Implement Pawn serialization and prisoner ownership transfer.
6. Persist pending action state and add reconnect expiry/recovery.
7. Test with two or more live RimWorld 1.6 clients over a LAN.


## Native remote factions and settlements

Each remote player is now represented locally by a distinct faction generated from
`Frontiers_PlayerFaction` and a native RimWorld `Settlement` world object at the
reported colony tile. The game component persists the player-ID/faction/settlement
references, updates settlement names and positions from authoritative host snapshots,
and removes the settlement when that peer's presence is removed. The faction identity
is retained so reconnecting does not create duplicate factions. Legacy marker objects
from earlier saves are cleaned up during world reconciliation.

This is a world-map representation and faction identity layer only. It does not
replicate the remote colony's map, pawns, buildings, stockpiles, work simulation or
combat. A remote settlement must not yet be treated as an actual synchronized battle
target or as a safe native trade endpoint.


## World compatibility fingerprint

Before a client presence update is accepted, the host now compares a SHA-256
fingerprint built from the world seed and tile count, planet coverage, rainfall,
temperature, population, landmark density, initial map size, pollution, selected
world faction definitions, scenario part types/definitions/settings, and the active
mod/DLC package IDs, declared versions and load order. The same fingerprint is
included in world snapshots and persisted with the session metadata. A mismatch
prevents remote colony synchronization. This is intentionally a fail-closed
compatibility check; the host still does not generate or transfer a world save.


## Transactional resource transfers

The Commerce button now accepts a semicolon-separated list of item definition names
and quantities, for example `Steel:100;Silver:50`. The sender's current colony map
is checked and the requested stacks are removed into a persisted local escrow before
the proposal is sent. The payload serializes each stack's ThingDef, stuff, count,
quality and hit points.

After the target accepts, the host persists a transfer record and delivers the
serialized payload to the target. The target places the reconstructed stacks on its
current map and sends an acknowledgement. The host then finalizes the sender's
escrow; rejection or a failed delivery restores the escrow. Delivery IDs are saved
on the receiver so a retransmission after reconnect does not normally duplicate
items. Pending host transfers are redelivered when the target reconnects, and
finalize/rollback notices are redelivered when the sender reconnects.

This first serializer deliberately supports only basic item stacks. It rejects
corpses, minified containers and items whose ThingComps contain state beyond
CompQuality. It does not yet serialize arbitrary modded comps, pawn inventories,
buildings, caravan cargo, reciprocal requested goods, or a full barter contract.
A process crash between item placement and the receiver's next save can still leave
a narrow cross-save recovery window; two-client gameplay testing is required.


## Colony population presence

Colony heartbeats now include the current map's free-colonist count. The value is
included in world snapshots and displayed beside each remote colony in the Frontiers
tab. This is a presence statistic only: pawn identities, needs, health, jobs and
simulation are not synchronized by this field.


## Global disconnect pause

The active LAN session now enters a five-minute pause when a registered peer disconnects. The host broadcasts the disconnected player's name and countdown; clients show a persistent wait/leave dialog and continue pumping the network while the simulation is paused. Clients retry the saved host address automatically. The host resumes only after all retained player identities have reconnected. At timeout the mod attempts to save `Frontiers-Reconnect` and shuts down the active session. Host-process crashes cannot execute a final save; clients retain their local saves and wait for the host to restart from its last save.
