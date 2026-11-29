# LAN protocol v1

This document describes the first application-level protocol layered over the TCP frame transport.

## Transport

- TCP, one connection per remote player.
- Every frame is a 4-byte little-endian signed length followed by UTF-8 JSON.
- Frame body must be between 1 byte and 1 MiB.
- A peer must not send concurrent writes without the per-connection send lock.
- The transport does not encrypt traffic. Use it only on a trusted LAN.

## Envelope

All messages use the `ProtocolMessage` data contract:

| Field | Type | Meaning |
| --- | --- | --- |
| `Version` | integer | Protocol version; currently 1 |
| `Type` | string | Message kind |
| `MessageId` | string | Unique message identifier |
| `PlayerName` | string? | Requested display name, only in hello |
| `PlayerId` | string? | Host-assigned stable ID for this session |
| `SessionId` | string? | Host session identifier |
| `Error` | string? | Human-readable rejection reason |

The wire representation is JSON. Message types currently recognized by the envelope validator are `hello`, `welcome`, `reject`, `ping`, and `pong`.

## Initial handshake

1. TCP connection is accepted. The host assigns a temporary connection-local peer ID.
2. The client sends exactly one `hello` with protocol version 1 and a display name of 1–24 characters.
3. The host validates the version and name, then assigns a new player GUID.
4. The host answers with `welcome`, containing the assigned `PlayerId` and the current `SessionId`.
5. If validation fails, the host answers with `reject`. The caller should then close the connection.
6. A second hello on the same connection is rejected.

The host player also receives a GUID when the session registry is created. Remote player GUIDs are currently session-scoped and are not yet persisted across save/load or reconnects.

## Authority and threading

The host's `HostSessionRegistry` is a game-thread-owned data structure. Network workers only enqueue raw payloads / connection events. The game thread must:
- drain `HostServer.TryDequeue`;
- call `OnPeerConnected` / `OnPeerDisconnected`;
- decode payloads with `ProtocolCodec.Deserialize`;
- pass hello messages to `TryAcceptHello`;
- serialize and send the returned response with `HostServer.SendToAsync`.

Do not pass RimWorld or Unity objects into protocol DTOs. Future world, trade, diplomacy and battle messages must contain plain data and be validated by the host before state is changed.

## Not implemented yet

- Client-side handshake orchestration and a main-menu host/join UI.
- Duplicate-name policy, authentication, encryption, reconnect leases and save/load persistence.
- Player/colony state replication and gameplay messages.
- Rate limits, flood protection and compatibility negotiation beyond the exact protocol version.


### World compatibility extension

The `colony_presence` payload carries `WorldFingerprint`, and the
`world_snapshot` payload carries the same field. It is a SHA-256 digest of the
world-generation inputs, scenario settings, and active mod/DLC package IDs,
versions and load order. Hosts reject presence updates with a missing or different
fingerprint; clients ignore snapshots with a different fingerprint. The field is
required by this implementation even though the envelope protocol version remains
unchanged, so clients must run the same Frontiers build.


### Trade transfer messages

A `trade_offer` action carries a `TradeOfferPayload` containing item stack
records (`DefName`, `StuffDefName`, `Count`, `Quality`, `HitPoints`). Once
the target accepts, the host sends `trade_deliver` with a `TradeDeliveryPacket`
to the target. The target replies with `trade_delivery_ack`. The host then sends
`trade_finalize` or `trade_rollback` to the sender. The host persists the transfer
state and redelivers unfinished deliveries/finalization notices on reconnect.
