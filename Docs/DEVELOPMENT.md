# Developer workflow

## RimWorld 1.7 toolchain

- Target framework: `net10.0`.
- Game reference assemblies: `Krafs.Rimworld.Ref` version `1.7.*-*` (includes the current 1.7 prerelease/stable reference package).
- Harmony API: `Lib.Harmony` 3.0.0-rc.10 at compile time; the runtime assembly is supplied by RimWorld and is not packaged with the mod.
- Use the explicit `PatchAll(Assembly)` overload; Harmony 3 deprecates the parameterless overload.
- Use the .NET 10 SDK. RimWorld 1.7 runs on Waylith and no longer uses the .NET Framework 4.7.2 target from 1.6.
- Do not package RimWorld or Waylith runtime assemblies with the mod.
- Lobby identity and preferences are persisted in per-instance user-local files; RimWorld 1.7 RimRef does not expose Unity PlayerPrefs.

## One-command local checks

Run from the repository root with the .NET 10 SDK:

```powershell
dotnet run --project Tests/NetworkingSmokeTest/NetworkingSmokeTest.csproj --configuration Release
dotnet restore Source/RimWorldFrontiers/RimWorldFrontiers.csproj
dotnet build Source/RimWorldFrontiers/RimWorldFrontiers.csproj --configuration Release --no-restore
```

The smoke test launches one TCP host and two independent client instances. It checks
simultaneous connections, client-to-host payloads, private delivery, broadcast,
disconnect detection and a fresh reconnection. It validates the transport layer
only; it does not load RimWorld, instantiate Waylith game objects or prove gameplay sync.

## Pull request checklist

- Keep protocol payloads as plain serializable data; never send Verse/game objects over the wire.
- Mutate RimWorld state only on the game thread. Network workers enqueue messages.
- Validate every client action on the host; never trust client-supplied counts,
  prices, ownership or destination identifiers.
- Make transfers idempotent and define rollback before adding a new transfer stage.
- Persist new session state through Scribe and test save/load compatibility.
- Add a transport or pure-logic test for each new protocol/state-machine behavior.
- Update the relevant document in `Docs/` and the user-facing limitations in
  `README.md`.
- Do not claim in-game multiplayer validation from a TCP smoke test.
- Verify API and runtime behavior on two actual RimWorld 1.7 / Waylith instances.

## Release procedure

1. Merge only reviewed changes whose build, XML validation and smoke test pass.
2. Run two real RimWorld 1.7 instances on a LAN for gameplay changes.
3. Create and push a version tag such as `v0.2.0-beta.1`.
4. The tag workflow builds, tests, packages the mod and publishes a GitHub
   pre-release with `BUILD-MANIFEST.txt`.
5. Keep the release marked as pre-release until the in-game test checklist passes.

## Known test gap

The CI environment does not currently have a licensed/installed RimWorld game runtime.
The CI compile uses RimRef's 1.7 reference assemblies, not the live Waylith executable.
Game API integration, actual save/load, caravan arrival UI and item delivery need
manual two-instance testing or a future dedicated game test runner.
