# CameraPlus Agent Guide

CameraPlus is a C# RimWorld mod that changes camera zoom/panning and replaces some vanilla pawn-label rendering with configurable map and edge markers. It is a Harmony-heavy runtime mod, so most behavior is driven by patches rather than by new RimWorld defs.

Start here before making non-trivial changes:

- [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for the current subsystem map and runtime data flow.
- [docs/HARMONY_PATCHES.md](docs/HARMONY_PATCHES.md) for every Harmony patch target, why it exists, and where it is risky.
- [docs/BUILD_AND_DEPENDENCIES.md](docs/BUILD_AND_DEPENDENCIES.md) for the build command, generated outputs, and dependency expectations.
- [docs/PERFORMANCE_REVIEW_BASELINE.md](docs/PERFORMANCE_REVIEW_BASELINE.md) for the known hot paths and suggested profiling focus for the upcoming performance review.

## Working Rules

- Run `env -u RIMWORLD_MOD_DIR ./scripts/build-quiet.sh` for the local Release build and all checks. It never deploys.
- Set `RIMWORLD_MOD_DIR` to the RimWorld 1.7 `Mods` directory to also deploy and create the ZIP. A running game stops the deployment.
- The command prints `ok`, or the failed step and the log path.
- `.steam-mods.json` repeats the mod version, the package versions and the image sizes for `modctl validate` in steam-mods. Update it when they change.
- The local build writes the verified `artifacts/CameraPlus.zip` and tests the installer in disposable folders.
- Active gameplay and companion projects target RimWorld 1.7, `net10.0`, and AnyCPU. The main output is `1.7/Assemblies/CameraPlus.dll`.
- Keep `scripts/rimworld_deploy_guard.py` as rendered from the steam-mods template. `scripts/install_payload.py` owns the installation rules.
- For macOS 1.7, select the outer installation `Mods` directory.
- For an existing install, compare every file outside `1.7/`, `About/`, and `LoadFolders.xml` with the stage before writing anything.
- If any frozen file is missing, changed, or unexpected, fail without changing the install, ZIP, or companion.
- Preserve matching frozen files and directories in place, including inode and modification time. Replace only the active folder and metadata.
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

The project files pin `Krafs.Rimworld.Ref` and the public `Lib.Harmony.Ref` package from NuGet.org.
The companion uses published `RimBridgeServer.Sdk` `2.0.0` from NuGet.org.
No local SDK package or feed is required. Keep the SDK excluded from runtime output.

`Directory.Build.props` owns `ModVersion`.
The normal build automatically mirrors it into `About/About.xml` and `About/Manifest.xml` before packaging.

`global.json` pins .NET SDK `10.0.400`. Publicised game references stay in each project's `obj/Publicised` directory.

`Brrainz.RimWorld.CrossPromotion` remains at its newest published version, `1.1.2`. It targets `net472`; only its `NU1701` restore warning is suppressed. Parent runtime checks must cover its startup.
