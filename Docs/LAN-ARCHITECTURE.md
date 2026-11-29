# LAN multiplayer architecture

## Target experience

Every participant owns a separate RimWorld colony on one shared world map. One participant hosts the session on their own computer. Other participants connect directly over the local network. No central service, account system, matchmaking backend, or Internet relay is part of the design.

The current target is RimWorld 1.6 on .NET Framework 4.7.2.

## Authority boundaries

The host is authoritative for shared-world facts: player and colony identities/ownership; world-map settlement ownership and presence; diplomacy, treaties, hostility and permissions; trade offers, acceptance and atomic settlement; cross-colony visits, raids, captures and their outcomes; session save metadata and reconnect leases.

A client remains responsible for its local colony simulation. It must not be trusted to declare the outcome of an interaction affecting another colony. The host validates intent, ownership, resources, permissions and state transitions, then publishes the accepted result.

## Important simulation constraint

RimWorld's normal raid, caravan, capture, faction, pawn and map systems are built around a single local game simulation. Making another player's live colony behave like a native faction is not achieved by merely drawing a marker on the world map. The integration layer must translate multiplayer actions into real RimWorld game objects and reconcile the results on both machines.

The implementation should prefer native RimWorld systems wherever they can represent the interaction. Cross-machine combat needs an explicit authority model for pawn orders, damage, downing, death, prisoner state, loot and map/tick progression. Never run two independent authoritative simulations of the same battle.

## LAN transport and protocol foundation

- `PacketFraming.cs` implements bounded 4-byte little-endian length-prefixed UTF-8 frames (maximum 1 MiB).
- `HostServer.cs` accepts TCP peers, assigns temporary connection-local IDs and queues connection/message/disconnect events.
- `LanClient.cs` connects to the host and queues received payloads.
- Both host and client serialize writes per connection so concurrent sends cannot interleave frame headers and bodies.
- `ProtocolMessage.cs` defines the v1 JSON envelope and hello-message factory.
- `HostSessionRegistry.cs` validates the initial hello and assigns session-scoped player GUIDs.

The host registry is deliberately game-thread-owned. Socket workers enqueue plain data only; the game thread drains the queue and applies session changes. The handshake is not authentication: the current design assumes a trusted LAN. Traffic is not encrypted.

This is still a foundation, not a playable mod. The client handshake flow, main-menu UI, world replication, save/load, and gameplay integrations are not implemented.

## RimWorld 1.6 build

The SDK-style project targets `net472` and references the RimWorld 1.6 reference assemblies via `Krafs.Rimworld.Ref`. Do not commit proprietary game assemblies. The minimal `RimWorldFrontiersMod` class is the game entry point; it intentionally does not start networking during mod construction.

## Next implementation milestones

1. Main-menu host/join UI and client-side handshake orchestration.
2. Host-side session lifecycle, duplicate-name policy, save/load and reconnect leases.
3. World-map presence represented through RimWorld-compatible settlements/factions.
4. Trade and diplomacy with host-validated, atomic state transitions.
5. Visit/raid instance lifecycle and a single authority for each cross-player battle.
6. Capture/prisoner transfer, reconnect/recovery and end-to-end LAN tests.

## Threading rule

Only immutable/plain data crosses the network boundary. Enqueue received payloads on worker tasks; parse, validate and apply game state on RimWorld's main thread. Do not retain Unity/RimWorld objects in network queues.
