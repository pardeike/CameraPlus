#!/usr/bin/env python3
"""Check the CameraPlus public payload against the source and its ZIP."""

from pathlib import Path
import sys
import zipfile


def payload_files(directory, ignore_finder=False):
    return {
        file.relative_to(directory).as_posix(): file.read_bytes()
        for file in directory.rglob("*")
        if file.is_file() and (not ignore_finder or file.name != ".DS_Store")
    }


def development_file(name):
    filename = Path(name).name
    return (filename in (".DS_Store", "0Harmony.dll")
            or filename.startswith("RimBridgeServer.") or filename.endswith(".BridgeTools.dll")
            or filename.endswith((".pdb", ".mdb", ".deps.json")) or "BridgeTools" in Path(name).parts)


def verify_package(repository, payload=None, archive=None):
    payload = payload or repository / "artifacts/package/CameraPlus"
    archive = archive or repository / "artifacts/CameraPlus.zip"
    expected = {}
    for name in (
        "1.1", "1.2", "1.3", "1.4", "1.5", "1.6", "1.7", "About",
        "Assemblies", "Defs", "Languages", "Resources", "Sounds", "Textures", "imgs",
    ):
        expected.update({f"{name}/{key}": value for key, value in payload_files(repository / name, ignore_finder=True).items()})
    for name in ("LICENSE", "LoadFolders.xml", "README.md"):
        expected[name] = (repository / name).read_bytes()
    # Match the existing release exclusion without changing frozen source files.
    expected = {name: value for name, value in expected.items() if not development_file(name)}
    required = ["1.7/Assemblies/CameraPlus.dll", "1.7/Assemblies/CrossPromotion.dll"]
    required += [
        "1.7/Defs/ShaderDefs/CameraPlusShaders.xml",
        "1.7/Shaders/CameraPlusBordered.frag.glsl",
        "1.7/Shaders/CameraPlusOutlineSeed.frag.glsl",
        "1.7/Shaders/CameraPlusOutlineJumpFlood.frag.glsl",
        "1.7/Shaders/CameraPlusOutlineComposite.frag.glsl",
        "1.7/Shaders/CameraPlusMarkerCopy.frag.glsl",
    ]
    for name in required:
        if not expected.get(name):
            raise ValueError(f"Missing required 1.7 payload: {name}")
    actual = payload_files(payload)
    with zipfile.ZipFile(archive) as zipped:
        names = [item.filename for item in zipped.infolist() if not item.is_dir()]
        if len(names) != len(set(names)):
            raise ValueError("Public ZIP contains duplicate paths")
        packaged = {name: zipped.read(name) for name in names}
    for label, files in (("Staged payload", actual), ("Public ZIP", packaged)):
        differences = sorted(name for name in expected.keys() | files.keys() if expected.get(name) != files.get(name))
        if differences:
            raise ValueError(f"{label} differs from source: {', '.join(differences[:8])}")
        for name in files:
            if development_file(name):
                raise ValueError(f"Development or private dependency in public payload: {name}")


if __name__ == "__main__":
    try:
        verify_package(Path(__file__).resolve().parent.parent, *map(Path, sys.argv[1:]))
    except (OSError, ValueError, zipfile.BadZipFile) as error:
        print(f"Package verification failed: {error}", file=sys.stderr)
        sys.exit(1)
