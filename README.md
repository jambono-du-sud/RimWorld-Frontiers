# RimWorld Frontiers

**LAN multiplayer with independent colonies on one shared RimWorld world.** Each player owns and manages a separate colony. This is not shared-colony co-op.

## Target
- RimWorld **1.6**
- .NET Framework 4.7.2
- Direct TCP over LAN; no Internet backend, account service, matchmaking server or relay.

## Current development status
This branch adds an in-game Frontiers LAN tab, host/client session lifecycle, a versioned hello/welcome handshake, colony-presence snapshots, saved player identities and reconnect tokens, native remote factions and settlements on the world map, and a host-authoritative request state machine for trade/raid/diplomacy/prisoner-transfer proposals.

**It is not yet a complete playable multiplayer mod.** Remote colonies now have distinct native RimWorld factions and native Settlement world objects, with stable player-to-faction references persisted in the save. Their colony maps, pawns, inventories and simulation are still not hosted or synchronized; entering/attacking these settlements is not yet a multiplayer battle. Trade acceptance does not yet move items, raid acceptance does not yet start a synchronized battle, battle results do not yet reconcile pawns/loot, and prisoner transfer does not yet move a Pawn between saves. This branch still requires a successful CI build and in-game LAN testing.

## Added in this branch
- Source/RimWorldFrontiers/UI/MainTabWindow_Frontiers.cs: in-game LAN panel to host or join, inspect remote colony presence, submit trade/raid/diplomacy/prisoner-transfer proposals, and respond to incoming requests.
- Source/RimWorldFrontiers/Sessions/FrontiersGameComponent.cs: game-thread session lifecycle, queue processing, periodic presence publication, save/load metadata, reconnect flow and world-marker reconciliation.
- Source/RimWorldFrontiers/Sessions/RemotePlayerRecord.cs and Defs/FactionDefs/FrontiersPlayerFaction.xml: persistent mapping from LAN player IDs to native RimWorld factions and settlements.
- Source/RimWorldFrontiers/Sessions/HostSessionRegistry.cs: stable player IDs, duplicate-name checks, retained reconnect tokens and session restoration.
- Source/RimWorldFrontiers/Sessions/HostActionAuthority.cs: host-side validation and state transitions for trade, raid, diplomacy and prisoner-transfer requests. This is a request/approval layer, not game-effect implementation.
- Source/RimWorldFrontiers/Networking/SessionPayloads.cs: serializable colony presence, world snapshots and action DTOs.
- Defs/MainButtonDefs/FrontiersMainButton.xml and Defs/WorldObjectDefs/RemoteColony.xml: LAN tab and persistent remote marker definitions.

## World compatibility
Each participant must currently load their own local copy of the same world. The host rejects colony-presence updates unless a SHA-256 fingerprint matches across the world seed, tile count, planet coverage, rainfall, temperature, population, landmark density, initial map size, pollution, world faction selection, scenario parts/settings, and active mod/DLC package IDs, versions and load order. This is a strict compatibility gate, not a world transfer mechanism: the host does not yet generate or distribute the planet itself.

## Remaining gameplay work
1. Generate/load the host's exact world on clients, including scenario and mod/DLC compatibility checks.
2. Materialize remote colonies as distinct settlements/factions with host-owned map/pawn state.
3. Add a transactional item/resource transfer layer for trade.
4. Instantiate synchronized raid maps and define a single authority for pawn orders, ticks, damage, death and loot.
5. Reconcile prisoner ownership, pawn serialization and capture/release between player saves.
6. Persist and restore pending action state, reconnect leases and host recovery.
7. Add integration tests with two real RimWorld 1.6 clients on a LAN.

See Docs/SESSION-IMPLEMENTATION.md, Docs/PROTOCOL-V1.md and Docs/LAN-ARCHITECTURE.md.
