# Session implementation status

## User-facing session panel
The Frontiers LAN main tab is registered through a MainButtonDef. In a loaded game it exposes player display name and TCP port; start host listener on all local interfaces; join by LAN address and port; disconnect; list the current host snapshot of known colony presences; create trade or raid proposals and respond to incoming requests.

This is an in-game tab, not a standalone main-menu lobby. The host must load a world and start hosting from inside that save.

## Session handshake and reconnect
The client sends protocol-v1 hello with its player name and, when reconnecting, its saved session ID and reconnect token. The host validates the protocol, checks the session ID/token, prevents duplicate names, and returns a stable player ID plus reconnect token. The host persists player IDs/names/tokens in the save. The client persists its own session ID/player ID/token and host address/port.

TCP sockets are intentionally not serialized. After loading a save, the player must press Join again. The host must load its save and start hosting on the same session before clients reconnect. Explicit token expiry/rotation remains future work.

## Colony presence
Every 600 game ticks, each peer sends its player ID, player name, colony label, map tile, world seed and world tile count. The host verifies seed and tile count against its own world, updates presence and broadcasts a snapshot. Clients store the snapshot and show colonies in the Frontiers tab.

The current implementation does not create a native world object/faction for each remote colony. It does not transmit the world-generation settings or planet grid. All participants must manually load worlds generated with the same seed and compatible settings/mods.

## Cross-colony proposals
The host checks that actor and target are registered players, rejects self-targeting and unsupported action types, and tracks request IDs to prevent duplicate pending submissions. The target can accept or reject. Supported proposal kinds are trade_offer, raid_declare, diplomacy and prisoner_transfer.

An accepted proposal is not yet a game effect. Trade does not escrow or move items, diplomacy does not yet update native faction relations, raid acceptance does not create a synchronized map, and prisoner transfer does not yet serialize or move a Pawn. Those operations must be implemented transactionally and validated by the host.

## Next engineering requirements
1. Add remote colony world objects and distinct per-player factions.
2. Generate or load the exact host world on clients and validate scenario, DLC, world-gen settings and mod hashes.
3. Implement inventory escrow and atomic trade settlement.
4. Build a single-authority battle instance with tick/order/damage/death/loot replication.
5. Implement Pawn serialization and prisoner ownership transfer.
6. Persist pending action state and add reconnect expiry/recovery.
7. Test with two or more live RimWorld 1.6 clients over a LAN.
