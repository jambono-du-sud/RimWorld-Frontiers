# LAN multiplayer architecture

## Target experience

Every participant owns a separate RimWorld colony on one shared world map. One participant hosts the session on their own computer. Other participants connect directly over the local network. No central service, account system, matchmaking backend, or Internet relay is part of the design.

## Authority boundaries

The host is authoritative for shared-world facts: player and colony identities/ownership; world-map settlement ownership and presence; diplomacy, treaties, hostility and permissions; trade offers, acceptance and atomic settlement; cross-colony visits, raids, captures and their outcomes; session save metadata and reconnect leases.

A client remains responsible for its local colony simulation. It must not be trusted to declare the outcome of an interaction affecting another colony. The host validates intent, ownership, resources, permissions and state transitions, then publishes the accepted result.

## Important simulation constraint

RimWorld's normal raid, caravan, capture, faction, pawn and map systems are built around a single local game simulation. Making another player's live colony behave like a native faction is not achieved by merely drawing a marker on the world map. The integration layer must translate multiplayer actions into real RimWorld game objects and reconcile the results on both machines.

The implementation should prefer native RimWorld systems wherever they can represent the interaction. Cross-machine combat needs an explicit authority model for pawn orders, damage, downing, death, prisoner state, loot and map/tick progression. Never run two independent authoritative simulations of the same battle.

## LAN transport foundation

PacketFraming.cs, HostServer.cs and LanClient.cs provide a small TCP transport:
- host binds to an explicitly selected address and port;
- frames are UTF-8 payloads preceded by a 4-byte length;
- payloads are capped at 1 MiB;
- socket tasks never access Unity or RimWorld state;
- host/client receive queues are intended to be drained by the game thread.

This is transport only. It does not yet authenticate players, parse protocol messages, synchronize a world, or implement gameplay. Those layers must be added before the mod is considered playable or safe for public networks. The current target is trusted LAN play.

## Next implementation milestones

1. Protocol envelope, version negotiation, player handshake and host-assigned stable IDs.
2. Host-side session registry, colony ownership and persistent world snapshot.
3. World-map presence represented through RimWorld-compatible settlements/factions.
4. Trade and diplomacy with host-validated, atomic state transitions.
5. Visit/raid instance lifecycle and a single authority for each cross-player battle.
6. Capture/prisoner transfer, reconnect/recovery and end-to-end LAN tests.

## Threading rule

Only immutable/plain data crosses the network boundary. Enqueue received payloads on worker tasks; parse, validate and apply game state on RimWorld's main thread. Do not retain Unity/RimWorld objects in network queues.
