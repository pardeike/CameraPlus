# CameraPlus Agent Guide

CameraPlus is a C# RimWorld mod that changes camera zoom/panning and replaces some vanilla pawn-label rendering with configurable map and edge markers. It is a Harmony-heavy runtime mod, so most behavior is driven by patches rather than by new RimWorld defs.

Start here before making non-trivial changes:

- [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for the current subsystem map and runtime data flow.
- [docs/HARMONY_PATCHES.md](docs/HARMONY_PATCHES.md) for every Harmony patch target, why it exists, and where it is risky.
- [docs/BUILD_AND_DEPENDENCIES.md](docs/BUILD_AND_DEPENDENCIES.md) for the build command, generated outputs, and dependency expectations.
- [docs/PERFORMANCE_REVIEW_BASELINE.md](docs/PERFORMANCE_REVIEW_BASELINE.md) for the known hot paths and suggested profiling focus for the upcoming performance review.

## Working Rules

- Run `./scripts/build-quiet.sh -c Release` after C# or dependency changes. It builds the main DLL, companion, staged payload, and verified ZIP.
- For local verification without deployment, pass `-p:RIMWORLD_MOD_DIR=`.
- Active gameplay and companion projects target RimWorld 1.7, `net10.0`, and AnyCPU. The main output is `1.7/Assemblies/CameraPlus.dll`.
- Every successful build produces `artifacts/CameraPlus.zip`. If `RIMWORLD_MOD_DIR` is set, the build also deploys the verified payload and ZIP.
- Deployment uses a global lock and refuses a running game. For macOS 1.7, select the outer installation `Mods` directory.
- For an existing install, compare every file outside `1.7/`, `About/`, and `LoadFolders.xml` with the stage before writing anything.
- If any frozen file is missing, changed, or unexpected, fail without changing the install, ZIP, or companion.
- Preserve matching frozen files and directories in place, including inode and modification time. Replace only the active folder and metadata.
- Run `./scripts/build-quiet.sh --test-install` for disposable install regression checks after a local Release build.
- The companion deploys to the selected Mods directory's sibling `BridgeTools/CameraPlus`. It never enters the public ZIP.
- Do not remove older version folders (`1.1` through `1.6`) unless the release packaging strategy is changed deliberately. `LoadFolders.xml` still points RimWorld at the per-version folders.
- Treat `1.1` through `1.6`, root `Resources`, `Originals/Effects`, and `Originals/Effects-1.6` as frozen content. Preserve their DLLs and resources.
- Put RimWorld 1.7 native shader definitions in `1.7/Defs/ShaderDefs` and GLSL files in `1.7/Shaders`.
- Keep the Unity projects and bundles for frozen versions unchanged.
- Keep Harmony patch changes narrow. A single patch can affect camera movement, all pawn rendering, all pawn labels, or other popular mods.
- Treat `Source/Main.cs`, `Source/DotTools.cs`, `Source/DotDrawer.cs`, `Source/MarkerCache.cs`, `Source/Caches.cs`, and `Source/FastUI.cs` as performance-sensitive. These run during camera updates, GUI frames, dynamic drawing, or per-pawn rendering.
- For interactive macOS UI checks, prefer Computer Use when available. Otherwise use `brrainztools`.
- Before release, start a new game and verify the marker regression checks and startup logs.

## Current Dependency Note

The projects pin `Krafs.Rimworld.Ref` `1.7.4990-unstable` and the public `Lib.Harmony.Ref` `3.0.0-rc.5` package from NuGet.org.
The companion uses published `RimBridgeServer.Sdk` `2.0.0` from NuGet.org.
No local SDK package or feed is required. Keep the SDK excluded from runtime output.

`Directory.Build.props` owns `ModVersion`, currently `3.4.9.0`.
The normal build automatically mirrors it into `About/About.xml` and `About/Manifest.xml` before packaging.

`global.json` pins .NET SDK `10.0.400`. Publicised game references stay in each project's `obj/Publicised` directory.

`Brrainz.RimWorld.CrossPromotion` remains at its newest published version, `1.1.2`. It targets `net472`; only its `NU1701` restore warning is suppressed. Parent runtime checks must cover its startup.
