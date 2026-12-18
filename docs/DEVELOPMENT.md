# Development

## Layout

| Project | Contents |
|---|---|
| `src/JA_ServerForge.Core` | Everything that isn't the interface, by namespace (see below). |
| `src/JA_ServerForge.App` | The Avalonia desktop application (views, view models, dialogs). No game logic. |
| `tests/JA_ServerForge.Tests` | xUnit v3 tests. |
| `tools/JA_ServerForge.ManifestGen` | Generates the packaged option lists from source. |
| `tools/JA_ServerForge.LiveCheck` | End-to-end check against a real dedicated server. |
| `tools/JA_ServerForge.Screenshots` | Renders every page off screen into PNGs (also a UI smoke test). |
| `tools/metadata` | Hand-checked metadata (`nicjk.curated.json`). |
| `build/publish.sh` | Release packaging. `installer/JA_ServerForge.iss` builds the Windows installer. |

The namespaces in `JA_ServerForge.Core`:

| Namespace | Contents |
|---|---|
| `Configuration` | The cfg parser and writer (the engine's own command and token rules), diffs, backups. |
| `Metadata` | The capability manifest model, the source scanner, the `cvarlist` parser, packaged manifests. |
| `GameAdapters` | Installations, detection, adapters, `GameCatalog` (a manifest checked against a build). |
| `Assets` | A read-only view of the game's search path, including pk3 files. |
| `BotManager` | Bot definitions, bot list files. |
| `MapManager` | Map scanning, rotations. |
| `ServerManager` | Server instances, the cfg builder, the process manager, RCON, status queries, runtime discovery. |
| `Profiles` | The data folder, state, profiles, the secret store. |

## Building

Needs the .NET SDK 10 or later. The code targets `net10.0`; a newer SDK builds it too.

```sh
dotnet build
dotnet test --project tests/JA_ServerForge.Tests
dotnet run --project src/JA_ServerForge.App
```

`global.json` opts into the Microsoft.Testing.Platform runner that xUnit v3 uses.

## Regenerating the packaged option lists

```sh
tools/generate_manifests.sh <OpenJK source> <NicJK source> "NicJK <commit>"
```

This writes `openjk.manifest.json` and `nicjk.manifest.json` into `src/JA_ServerForge.Core/Metadata/Packaged/`;
they are embedded in the program. Rerun it when NicJK adds, removes or changes options. The interface builds its
controls from the manifest, so new options need no interface changes:
- new saber systems or blocking modes go into `tools/metadata/nicjk.curated.json`;
- options that only older builds have go into its `legacyCvars`, so those builds keep working.

## Adding a game adapter

1. Implement `IGameAdapter` (`src/JA_ServerForge.Core/GameAdapters/Adapters.cs`):
   - `Detect` scores the installation using `InstallationEvidence` (executable name, strings in the binaries,
     mod folders).
   - `LoadManifest` returns its option list.
2. Optionally generate a manifest for it with ManifestGen, add it as an embedded resource and a curated file for
   its special features (saber systems, block modes).
3. Register it in `AdapterRegistry.All`.

Features appear in the interface from the manifest content (`SaberSystems`, `BlockModes`, bitmask cvars), so an
adapter needs no interface code.

## Checks before a release

```sh
dotnet test --project tests/JA_ServerForge.Tests
dotnet run --project tools/JA_ServerForge.Screenshots -- <out> <game folder> [mod] [exe]
dotnet run --project tools/JA_ServerForge.LiveCheck -- <work> <game folder> <mod> <exe>
```

- **Screenshots** writes nothing to the game folder.
- **LiveCheck** starts real dedicated servers in LAN mode with their own home folders, and checks that nothing is
  written to the game folder.
