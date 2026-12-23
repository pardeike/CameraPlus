# Build and dependencies

Run the local build from the repository root:

```sh
env -u RIMWORLD_MOD_DIR ./scripts/build-quiet.sh
```

The command builds the 1.7 gameplay DLL and matching development companion. It stages the public payload and creates `artifacts/CameraPlus.zip`.
It verifies every packaged file against the source payload. It prints exactly `ok` after all requested steps succeed.
The default configuration is Release. Without `RIMWORLD_MOD_DIR`, the command also runs the installer tests.
Full output stays in the ignored `.builds/build.log`. Failure output names the failed step and log file.

The repository has no independent automated gameplay test project. Compilation and package checks do not prove runtime behavior.
The development companion exposes `cameraplus/validate_render_targets` through GABS after a rendered RimWorld 1.7 launch.
Its four regression cases check null and existing render targets after successful blits and injected blit failures.
All four must preserve the original target. The test restores render state and removes its temporary Harmony patch.
Before release, start a new game, run the live regression checks, and inspect startup errors.

## Outputs and frozen content

- `1.7/Assemblies/CameraPlus.dll`: active gameplay assembly.
- `1.7/Assemblies/CrossPromotion.dll`: existing cross-promotion helper.
- `artifacts/BridgeTools/CameraPlus/CameraPlus.BridgeTools.dll`: development companion.
- `artifacts/package/CameraPlus/`: public staging folder.
- `artifacts/CameraPlus.zip`: ZIP with metadata and version folders at its root, matching the previous release layout.

The active projects target `net10.0` and AnyCPU. `global.json` pins SDK `10.0.400`.
Builds leave `1.1` through `1.6`, shared resources, and previous Unity projects unchanged.
`LoadFolders.xml` selects the appropriate assembly folder for each game version. RimWorld 1.7 loads marker shaders from native defs and GLSL in `1.7/`.

Root `Resources`, `1.6/Resources`, `Originals/Effects`, and `Originals/Effects-1.6` remain frozen.

## Deployment

When `RIMWORLD_MOD_DIR` is set, the normal build also deploys the verified payload and ZIP.
For macOS RimWorld 1.7, select the outer installation's `Mods` directory, beside `RimWorld.app`.
The guard rejects the older `RimWorldMac.app/Mods` alias when it points at the same physical Mods directory.

`scripts/rimworld_deploy_guard.py` is the deploy guard that the mods share. Its source is the steam-mods template.
Deployment acquires a global lock for the physical Mods directory and mod name. It then checks that RimWorld is stopped.
For an existing install, it compares all files outside `1.7/`, `About/`, and `LoadFolders.xml` with the stage.
If a frozen file is missing, changed, or unexpected, deployment fails before any install, ZIP, or companion write.
Matching frozen files and directories stay in place. Their bytes, inode, and modification time remain unchanged.
The installer replaces only `1.7/`, `About/`, and `LoadFolders.xml`. A fresh install receives the full staged payload.
After that succeeds, it copies the ZIP to `Mods/CameraPlus.zip`.
It copies the matching companion to the logical Mods directory's sibling `BridgeTools/CameraPlus` folder.
It verifies deployed payload and ZIP bytes against source. It also compares the deployed companion with the current build.

For a public candidate, pass `-p:BuildBridgeTools=false` to the final build.
The public payload always excludes companions, SDK assemblies, private Harmony copies, debug symbols, and Finder metadata.
The build does not publish anything.

The installer tests in `scripts/test_install.py` invoke the actual MSBuild install target in temporary directories under `artifacts/`.
They verify frozen bytes, inode, and modification time, active-file and metadata updates, fresh installation, and rejection before writes.
They do not use the real game installation or start RimWorld.

## Dependencies

The 1.7 port uses these pinned versions. Harmony references come from the public NuGet.org package.
The companion uses published `RimBridgeServer.Sdk` `2.0.0` from NuGet.org.

| Package | Version | Use |
| --- | --- | --- |
| `Krafs.Rimworld.Ref` | `1.7.4990-unstable` | Game reference assemblies for both projects |
| `Lib.Harmony.Ref` | `3.0.0-rc.5` | Compile-time Harmony API |
| `RimBridgeServer.Sdk` | `2.0.0` | Published companion SDK from NuGet.org, excluded from runtime output |
| `TaskPubliciser` | `1.0.3` | Private build task |
| `Brrainz.RimWorld.CrossPromotion` | `1.1.2` | Existing cross-promotion helper |

The Harmony mod supplies runtime Harmony. The package reference does not ship a private Harmony DLL.
No local SDK package or feed is required.
`NuGet.Config` selects NuGet.org and excludes local package feeds.
The public-only build can skip the companion with `-p:BuildBridgeTools=false`.

CrossPromotion has no newer published package. Its released assembly targets `net472`, so the project suppresses only its `NU1701` restore warning.
This preserves the existing integration. It does not establish runtime compatibility with 1.7.

The publiciser reads `ref/net10.0/Assembly-CSharp.dll` and writes a private copy under each project's `obj/Publicised` directory.
It does not rewrite the NuGet reference cache. This preserves the existing private-member access pattern without sharing generated references between builds.

`Directory.Build.props` remains the version owner. The 1.7 candidate is `3.4.9.0`.
The build automatically mirrors `ModVersion` into `About/About.xml` and `About/Manifest.xml` before packaging.
Both projects also derive their assembly, file, package, and informational versions from `ModVersion`.

Native GLSL does not receive Unity’s `_MainTex_TexelSize` automatically.
Outline shaders query `textureSize` directly for neighbor and antialias spacing.
The 2026-10-31 combined-mod test regenerated marker/outline caches and passed
the live CameraPlus checks after a restart.
