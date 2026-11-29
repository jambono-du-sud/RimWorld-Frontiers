# LAN multiplayer architecture

## Target experience
Each participant owns a separate RimWorld colony on one shared world map. One participant hosts on their own computer; others connect directly over LAN. No central service, account system, matchmaking backend or Internet relay is planned. Target: RimWorld 1.6 on .NET Framework 4.7.2.

## Authority boundaries
The host is authoritative for shared-world facts: player and colony identities/ownership; world-map settlement ownership and presence; diplomacy, treaties, hostility and permissions; trade offers and atomic settlement; cross-colony visits, raids, captures and outcomes; session save metadata and reconnect leases.

A client remains responsible for its local colony simulation. It must not be trusted to declare the outcome of an interaction affecting another colony. The host validates intent, ownership, resources, permissions and state transitions, then publishes the accepted result.

## Implemented foundation
- Bounded TCP framing and serialized per-peer writes.
- Versioned JSON hello/welcome/reject protocol.
- In-game Frontiers LAN tab for host and join, including saved address/port and reset of stale session credentials.
- Host-side peer/player registry, duplicate-name checks, stable player IDs and reconnect tokens.
- GameComponent drains network queues on the game thread.
- Periodic colony-presence DTOs and host-broadcast snapshots.
- Save metadata for session ID, player ID, reconnect token, host address, port and known colonies/player identities.
- Remote colony world-map markers are created as a dedicated saved WorldObjectDef; they do not create a local map.
- Host-side proposal state machine and accept/reject flow for trade, raid, diplomacy and prisoner-transfer request kinds.

## World synchronization limitations
The current snapshot exchanges player identity, colony name, tile, world seed and tile count. The host rejects colony updates whose seed or tile count differs. Clients still need the same world-generation seed, scenario, DLCs, generation settings and compatible mod list. The host does not yet transmit or generate the planet grid itself.

The world-map icons are remote-colony marker WorldObjects only. They are not native Settlement instances with their own Faction, Map, Pawn roster, storyteller or simulation. Clicking a marker does not enter the remote player's real colony.

## Cross-player gameplay limitations
The action authority validates and records proposals only. It does not yet execute item transfer, faction diplomacy, map generation, pawn simulation, damage, deaths, prisoner transfer or loot reconciliation. The raid state machine intentionally requires one authority for each battle; two independent simulations of the same battle must never be treated as authoritative.

The next layer must add a deterministic host-owned world/faction registry; transactional inventory escrow and settlement for trades; synchronized battle instances with one simulation authority; Pawn identity/serialization and prisoner/capture transfer; and persistence for pending actions and reconnect leases.

## Threading
Only plain DTO data crosses the network boundary. Socket workers enqueue payloads and connection events. Parsing, validation and game-state changes happen on RimWorld's main thread. Never pass Unity or RimWorld objects through network queues.
