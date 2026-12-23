#!/usr/bin/env python3
"""Install the staged payload and leave matching frozen files in place."""

from pathlib import Path
import shutil
import sys

from rimworld_deploy_guard import DeployError, validate_mod_directory
from verify_package import payload_files


def checked_payload(directory: Path) -> dict[str, bytes]:
    if directory.is_symlink() or not directory.is_dir():
        raise DeployError(f"Payload must be a physical directory: {directory}")
    for path in directory.rglob("*"):
        if path.is_symlink() or not (path.is_file() or path.is_dir()):
            raise DeployError(f"Refusing non-physical payload entry: {path}")
    return payload_files(directory)


def frozen_payload(files: dict[str, bytes]) -> dict[str, bytes]:
    return {name: content for name, content in files.items()
            if name.split("/")[0] not in ("1.7", "About") and name != "LoadFolders.xml"}


def install_payload(stage: Path, destination: Path) -> None:
    staged = checked_payload(stage)
    for name in ("1.7", "About"):
        if not (stage / name).is_dir():
            raise DeployError(f"Staged payload is missing directory {name}")
        if (destination / name).exists() and not (destination / name).is_dir():
            raise DeployError(f"Installed payload directory is a file: {destination / name}")
    if not (stage / "LoadFolders.xml").is_file():
        raise DeployError("Staged payload is missing LoadFolders.xml")
    if (destination / "LoadFolders.xml").is_dir():
        raise DeployError("Installed LoadFolders.xml is a directory")
    source_root, target_root = stage.resolve(), destination.resolve()
    if source_root == target_root or source_root in target_root.parents or target_root in source_root.parents:
        raise DeployError("Staged and installed payload directories must not overlap")

    if not destination.exists():
        shutil.copytree(stage, destination)
        return

    # Complete this comparison before replacing active files, metadata, ZIP, or companion.
    expected = frozen_payload(staged)
    installed = frozen_payload(checked_payload(destination))
    differences = [
        ("missing", sorted(expected.keys() - installed.keys())),
        ("unexpected", sorted(installed.keys() - expected.keys())),
        ("changed", sorted(name for name in expected.keys() & installed.keys() if expected[name] != installed[name])),
    ]
    diagnostic = "; ".join(f"{kind}: {', '.join(names[:8])}" for kind, names in differences if names)
    if diagnostic:
        raise DeployError(f"Installed frozen payload differs from stage; {diagnostic}")

    # Frozen files and directories receive no copy, removal, or metadata writes.
    for name in ("1.7", "About"):
        if (destination / name).exists():
            shutil.rmtree(destination / name)
        shutil.copytree(stage / name, destination / name)
    shutil.copy2(stage / "LoadFolders.xml", destination / "LoadFolders.xml")


if __name__ == "__main__":
    try:
        stage, mods, name = sys.argv[1:]
        install_payload(Path(stage), validate_mod_directory(Path(mods), name, name).main_destination)
    except (DeployError, OSError, ValueError) as error:
        print(f"error: {error}", file=sys.stderr)
        sys.exit(1)
