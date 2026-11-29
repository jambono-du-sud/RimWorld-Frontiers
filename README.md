# RimWorld Frontiers

**LAN multiplayer with independent colonies on one shared RimWorld world.** Each player owns and manages a separate colony. This is not shared-colony co-op.

## Current status

Early technical foundation. The repository now contains a TCP LAN transport layer and architecture notes. **There is not yet a playable mod, game UI, shared-world synchronization, or working raid/trade/capture integration.** Do not install this as a functional multiplayer release.

## Intended gameplay

- One player hosts directly from their PC; others join over the LAN using the host's local IP and port.
- Every participant owns a separate colony on the same planet.
- Other players' colonies should be represented as real world entities, not just decorative markers.
- Trade, diplomacy, visits, raids, battles, prisoner capture and territory changes must be validated and reconciled across clients.
- No Internet backend, account service, matchmaking server or relay is planned.

## Technical foundation

- `Source/RimWorldFrontiers/Networking/PacketFraming.cs`: bounded length-prefixed UTF-8 frames.
- `Source/RimWorldFrontiers/Networking/HostServer.cs`: host-side TCP listener and incoming message queue.
- `Source/RimWorldFrontiers/Networking/LanClient.cs`: client-side TCP connection and incoming message queue.
- `Docs/LAN-ARCHITECTURE.md`: authority model, simulation constraints and milestones.

Network tasks must never access Unity or RimWorld objects. The game thread will drain queued messages, validate them, and apply state changes. The host is authoritative for shared-world state and all cross-colony actions.

## Important implementation constraint

RimWorld's normal raid, caravan, faction, pawn, prisoner and map systems assume one local simulation. Cross-player battles therefore need a carefully defined single authority and explicit reconciliation of pawn orders, damage, death, prisoners, loot and map/tick progression. A transport connection alone does not make these systems multiplayer.

## Build

The networking foundation targets .NET Framework 4.7.2 and is isolated from RimWorld assemblies for now. Game integration will be pinned to the exact RimWorld version and local Managed assembly paths before a playable mod entry point is added. Do not commit proprietary RimWorld assemblies.

## Next milestones

1. Protocol envelope, version negotiation, player handshake and stable player/colony IDs.
2. Host-authoritative session registry and save/load.
3. Shared planet representation using native RimWorld world objects.
4. Trade and diplomacy with atomic host validation.
5. Native visits, raids and single-authority cross-player combat.
6. Capture/prisoner transfer, reconnect/recovery and LAN integration tests.
