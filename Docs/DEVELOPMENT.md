# Developer workflow

## One-command local checks

Run from the repository root:

```powershell
dotnet run --project Tests/NetworkingSmokeTest/NetworkingSmokeTest.csproj --configuration Release
dotnet restore Source/RimWorldFrontiers/RimWorldFrontiers.csproj
dotnet build Source/RimWorldFrontiers/RimWorldFrontiers.csproj --configuration Release --no-restore
```

The smoke test launches one TCP host and two independent client instances. It checks
simultaneous connections, client-to-host payloads, private delivery, broadcast,
disconnect detection and a fresh reconnection. It validates the transport layer
only; it does not load RimWorld, instantiate Unity objects or prove gameplay sync.

## Pull request checklist

- Keep protocol payloads as plain serializable data; never send Verse/Unity objects
  over the wire.
- Mutate RimWorld state only on the game thread. Network workers enqueue messages.
- Validate every client action on the host; never trust client-supplied counts,
  prices, ownership or destination identifiers.
- Make transfers idempotent and define rollback before adding a new transfer stage.
- Persist new session state through Scribe and test save/load compatibility.
- Add a transport or pure-logic test for each new protocol/state-machine behavior.
- Update the relevant document in `Docs/` and the user-facing limitations in
  `README.md`.
- Do not claim in-game multiplayer validation from a TCP smoke test.

## Release procedure

1. Merge only reviewed changes whose build, XML validation and smoke test pass.
2. Run two real RimWorld 1.6 instances on a LAN for gameplay changes.
3. Create and push a version tag such as `v0.1.0-beta.1`.
4. The tag workflow builds, tests, packages the mod and publishes a GitHub
   pre-release with `BUILD-MANIFEST.txt`.
5. Keep the release marked as pre-release until the in-game test checklist passes.

## Known test gap

The CI environment does not currently have a licensed/installed RimWorld game
runtime. Game API integration, actual save/load, caravan arrival UI and item
delivery need manual two-instance testing or a future dedicated game test runner.
