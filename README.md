# RimWorld Frontiers

**Independent-colony multiplayer for RimWorld.** Each player owns and manages a separate colony on one shared world. Players can eventually trade, cooperate, form alliances, visit one another, or fight.

This project is **not** a shared-colony co-op mode: colony ownership and authority are per player.

## Project status

Early development scaffold. No playable multiplayer synchronization is implemented yet.

## Design goals

- One authoritative host owns the canonical shared-world state.
- Each connected player is assigned an independent colony identity.
- The host validates ownership-sensitive commands (colony edits, trade, diplomacy, raids).
- Network I/O runs away from RimWorld/Unity state; received messages are queued for processing on the game thread.
- Disconnects and saves must not silently transfer colony ownership.

## Planned milestones

1. **Foundation:** mod entry point, configuration, protocol framing, host/client transport, session lifecycle.
2. **Persistence:** stable player/colony IDs and host-side save/load.
3. **World presence:** shared-world registry and colony presence.
4. **Diplomacy and trade:** proposals, validation, atomic trade settlement.
5. **Visits and conflict:** caravan/visit requests, raids and combat synchronization.
6. **Hardening:** reconnects, version negotiation, abuse resistance and automated tests.

## Repository layout (planned)

- `About/` — RimWorld mod metadata.
- `Source/RimWorldFrontiers/` — C# mod and networking code.
- `Docs/` — architecture and protocol notes.
- `Tests/` — protocol and domain-level tests.

## Build prerequisites

- A compatible RimWorld installation.
- .NET SDK / MSBuild compatible with the target RimWorld version.
- RimWorld managed assemblies supplied locally by the developer.

Do not commit RimWorld game assemblies or other proprietary game files. The target game version and exact API references will be pinned once the local build environment is established.

## Development principles

- Never let a socket thread access Unity or RimWorld objects.
- Treat every client message as untrusted input.
- The host is authoritative for shared state and all cross-colony actions.
- Keep the simulation model separate from transport and UI code.
- Document limitations honestly; a networking scaffold is not yet a synchronized multiplayer game.

## License

Not specified yet. Do not assume this project is open for relicensing or reuse until a license is added.
