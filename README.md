# RimWorld Frontiers

**LAN multiplayer with independent colonies on one shared RimWorld world.** Each player owns and manages a separate colony. This is not shared-colony co-op.

## Target
- RimWorld **1.7**
- .NET **10.0** / Waylith
- Direct TCP over LAN; no Internet backend, account service, matchmaking server or relay.

## Current development status
This branch adds a pre-game Multiplayer entry point and LAN lobby manager (available from the RimWorld start screen before a world is loaded), alongside the in-game Frontiers LAN tab and host/client session lifecycle, a versioned hello/welcome handshake, colony-presence snapshots (including live free-colonist counts), saved player identities and reconnect tokens, native remote factions and settlements on the world map, a strict world/scenario/mod/DLC compatibility fingerprint, and host-mediated escrowed item transfers for trade offers.

**It is not yet a complete playable multiplayer mod.** Remote colonies now have distinct native RimWorld factions and native Settlement world objects, with stable player-to-faction references persisted in the save. Their colony maps, pawns, inventories and simulation are still not hosted or synchronized; entering/attacking these settlements is not yet a multiplayer battle. Trade now moves supported basic item stacks after target approval, using local escrow, serialized item data, host-persisted transfer state, delivery acknowledgements and rollback on rejection/failure. Complex ThingComps, corpses, minified items, reciprocal barter demands and a narrow crash-during-save recovery window are not covered. Raid acceptance still does not start a synchronized battle, battle results do not reconcile pawns/loot, and prisoner transfer does not move a Pawn between saves. CI builds pass, but two-client in-game LAN testing is still required.

## RimWorld 1.7 port
The 1.7 build targets .NET 10 and uses the 1.7 RimRef reference assemblies. It is a separate binary target from the old 1.6/.NET Framework build; do not install a 1.6 DLL on RimWorld 1.7. This port updates the compile/runtime target and compatibility metadata. It does not by itself prove that all in-game APIs and multiplayer flows behave correctly under Waylith; test with two real 1.7 instances before treating it as stable.

## Added in this branch
- Source/RimWorldFrontiers/UI/MainTabWindow_Frontiers.cs: in-game LAN panel to host or join, inspect remote colony presence, submit trade/raid/diplomacy/prisoner-transfer proposals, and respond to incoming requests.
- Source/RimWorldFrontiers/Sessions/FrontiersGameComponent.cs: game-thread session lifecycle, queue processing, periodic presence publication (including free-colonist counts), save/load metadata, reconnect flow and world-marker reconciliation.
- Source/RimWorldFrontiers/Sessions/RemotePlayerRecord.cs and Defs/FactionDefs/FrontiersPlayerFaction.xml: persistent mapping from LAN player IDs to native RimWorld factions and settlements.
- Source/RimWorldFrontiers/Sessions/HostSessionRegistry.cs: stable player IDs, duplicate-name checks, retained reconnect tokens and session restoration.
- Source/RimWorldFrontiers/Sessions/HostActionAuthority.cs and TradeTransactionState.cs: host-authoritative action approval plus persisted item escrow/transfer state.
- Source/RimWorldFrontiers/Sessions/WorldCompatibilityFingerprint.cs: deterministic world, scenario and active mod/DLC compatibility fingerprint.
- Source/RimWorldFrontiers/Networking/SessionPayloads.cs: serializable colony presence, world snapshots, action DTOs and trade item/delivery payloads.
- Defs/MainButtonDefs/FrontiersMainButton.xml and Defs/WorldObjectDefs/RemoteColony.xml: LAN tab and persistent remote marker definitions.

## Pre-game multiplayer lobby

The start screen now exposes a Frontiers Multiplayer window. The host can create a LAN lobby, clients can join by address and port, and the host can freeze the participant roster. Player IDs, reconnect tokens and the locked participant manifest are stored locally so an original participant can reconnect after a disconnect or application restart. The native page progression is blocked while a locked manifest is offline or incomplete. Once frozen, new identities are rejected.

The lobby now advertises active sessions using IPv4 multicast and displays a live LAN session list. A client can join a discovered session directly without manually entering its address. Discovery uses UDP multicast 239.255.42.99:27856; gameplay remains on the host-selected TCP port (default 27855). Each running RimWorld process claims a stable local instance slot so two game instances on the same PC receive separate player identities and separate saved lobby preferences. On RimWorld 1.7, these settings are stored in per-instance files under the user's local application-data folder rather than Unity PlayerPrefs. The browser currently lists live lobbies only; it does not catalogue offline world saves or transfer a host-generated world file. Two-client in-game testing remains required.

## World compatibility
Each participant must currently load their own local copy of the same world. The host rejects colony-presence updates unless a SHA-256 fingerprint matches across the world seed, tile count, planet coverage, rainfall, temperature, population, landmark density, initial map size, pollution, world faction selection, scenario parts/settings, and active mod/DLC package IDs, versions and load order. This is a strict compatibility gate, not a world transfer mechanism: the host does not yet generate or distribute the planet itself.

## Remaining gameplay work
1. Generate/distribute one host-authored world instead of requiring separately generated worlds to match.
2. Extend trade serialization to arbitrary supported item comps and reciprocal requested goods; close the save/crash recovery window.
3. Instantiate synchronized raid maps and define a single authority for pawn orders, ticks, damage, death and loot.
4. Reconcile prisoner ownership, pawn serialization and capture/release between player saves.
5. Complete host recovery and run integration tests with two real RimWorld 1.7 clients on a LAN.

See Docs/SESSION-IMPLEMENTATION.md, Docs/PROTOCOL-V1.md, Docs/LAN-ARCHITECTURE.md, Docs/LAN-DISCOVERY.md and Docs/HOST-CONNECTION-MONITOR.md.


## Builds and releases
- Pull-request builds upload an installable `RimWorldFrontiers-1.7.zip` workflow artifact.
- Pushing a version branch named `v*` runs the release workflow and publishes a GitHub **pre-release** with the installable ZIP. Releases remain marked pre-release until two-client in-game testing validates the mod.


## Lobby Frontiers — identité et préparation

Avant de créer un monde multijoueur, chaque joueur peut définir l'identité de sa colonie (nom, emblème, couleur et devise). L'hôte verrouille ensuite le roster et chaque joueur doit confirmer « Je suis prêt » ; la création du monde reste bloquée tant que tous les membres inscrits ne sont pas connectés et prêts.

Dans la partie, l'onglet Frontiers permet déjà les propositions de commerce, diplomatie et conflit. La demande d'aide est une notification/coordination entre joueurs : elle ne téléporte pas automatiquement des colons et ne crée pas encore de caravane synchronisée. Les transferts de caravanes et leurs conséquences sur la carte du monde nécessitent une intégration de simulation dédiée.
