# RimWorld Frontiers

**LAN multiplayer with independent colonies on one shared RimWorld world.** Each player owns and manages a separate colony. This is not shared-colony co-op.

## Target and current status

- Target game version: **RimWorld 1.6**.
- Build target: **.NET Framework 4.7.2** with RimWorld 1.6 reference assemblies.
- The repository now has a RimWorld mod entry point, TCP transport hardening, a versioned JSON protocol envelope and a host-side player handshake registry.
- **This is still an early development scaffold, not a playable multiplayer release.** There is no host/join menu, no client handshake UI, no shared-world synchronization, and no working raid/trade/capture integration yet. The code has not been compiled or tested in RimWorld in this development environment.

## Intended gameplay

- One player hosts directly from their PC; others join over the LAN using the host's local IP and port.
- Every participant owns a separate colony on the same planet.
- Other players' colonies should be represented as real world entities, not just decorative markers.
- Trade, diplomacy, visits, raids, battles, prisoner capture and territory changes must be validated and reconciled across clients.
- No Internet backend, account service, matchmaking server or relay is planned.

## Current technical foundation

- `Source/RimWorldFrontiers/Networking/PacketFraming.cs`: bounded length-prefixed UTF-8 frames.
- `Source/RimWorldFrontiers/Networking/HostServer.cs`: host-side TCP listener, incoming event queue and serialized per-peer writes.
- `Source/RimWorldFrontiers/Networking/LanClient.cs`: client-side TCP connection and serialized writes.
- `Source/RimWorldFrontiers/Networking/ProtocolMessage.cs`: protocol v1 JSON envelope and hello-message factory.
- `Source/RimWorldFrontiers/Sessions/HostSessionRegistry.cs`: host-assigned session/player IDs and initial hello validation.
- `Source/RimWorldFrontiers/RimWorldFrontiersMod.cs`: minimal RimWorld mod entry point.
- `Docs/LAN-ARCHITECTURE.md`: authority model, simulation constraints and roadmap.
- `Docs/PROTOCOL-V1.md`: protocol envelope and handshake contract.

Network tasks must never access Unity or RimWorld objects. The game thread will drain queued messages, validate them, and apply state changes. The host is authoritative for shared-world state and all cross-colony actions.

## Important implementation constraint

RimWorld's normal raid, caravan, faction, pawn, prisoner and map systems assume one local simulation. Cross-player battles therefore need a carefully defined single authority and explicit reconciliation of pawn orders, damage, death, prisoners, loot and map/tick progression. A transport connection alone does not make these systems multiplayer.

## Build

The SDK-style project targets `net472` and references `Krafs.Rimworld.Ref` 1.6 reference assemblies. Build output is directed to the mod's `Assemblies` folder. Reference assemblies are compile-time inputs only; do not commit or distribute proprietary RimWorld game assemblies.

## Next milestones

1. Add main-menu host/join UI and client-side handshake orchestration.
2. Add game-thread session ticking, duplicate-name policy and robust disconnect handling.
3. Add persistent host-authoritative player/colony registry and save/load.
4. Represent each player's colony on the shared planet using native RimWorld world objects.
5. Implement host-validated trade and diplomacy state transitions.
6. Implement visits, raids and single-authority cross-player combat.
7. Implement capture/prisoner transfer, reconnect/recovery and LAN integration tests.
