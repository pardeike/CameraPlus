#!/usr/bin/env python3
"""Exercise the real install target only in disposable repository directories."""

from pathlib import Path
import hashlib
import os
import shutil
import subprocess
import tempfile
import unittest


REPOSITORY = Path(__file__).resolve().parent.parent
STAGE = REPOSITORY / "artifacts/package/CameraPlus"


def snapshot(directory):
    result = {}
    for path in [directory, *directory.rglob("*")]:
        info = path.stat()
        result[path.relative_to(directory).as_posix()] = (
            info.st_ino, info.st_mtime_ns,
            hashlib.sha256(path.read_bytes()).hexdigest() if path.is_file() else None,
        )
    return result


class InstallTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        if not STAGE.is_dir() or not (REPOSITORY / "artifacts/CameraPlus.zip").is_file():
            raise RuntimeError("Run the local Release build before disposable install checks.")

    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory(prefix="install check ", dir=REPOSITORY / "artifacts")
        self.addCleanup(self.temporary.cleanup)
        self.root = Path(self.temporary.name)
        self.mods = self.root / "Mods"
        self.mods.mkdir()
        self.destination = self.mods / "CameraPlus"
        self.archive = self.mods / "CameraPlus.zip"
        self.archive.write_bytes(b"previous ZIP")
        self.companion = self.root / "BridgeTools/CameraPlus/CameraPlus.BridgeTools.dll"
        self.companion.parent.mkdir(parents=True)
        self.companion.write_bytes(b"previous companion")

    def existing_install(self):
        shutil.copytree(STAGE, self.destination)
        # Fixed old timestamps make accidental copy/replacement observable.
        for path in reversed([self.destination, *self.destination.rglob("*")]):
            os.utime(path, ns=(946684800000000000, 946684800000000000))

    def install(self):
        return subprocess.run([
            "dotnet", "msbuild", str(REPOSITORY / "Source/CameraPlus.csproj"),
            "-nologo", "-verbosity:quiet", "/target:_CopyToRimworldUnlocked",
            f"/property:RIMWORLD_MOD_DIR={self.mods}", "/property:Configuration=Release",
            "/property:Platform=AnyCPU", "/property:RimworldDeployGuardInner=true",
            "/property:BuildBridgeTools=true",
        ], cwd=REPOSITORY, capture_output=True, text=True)

    def assert_current_install(self):
        for source in STAGE.rglob("*"):
            if source.is_file():
                self.assertEqual(source.read_bytes(), (self.destination / source.relative_to(STAGE)).read_bytes())
        self.assertEqual(self.archive.read_bytes(), (REPOSITORY / "artifacts/CameraPlus.zip").read_bytes())
        self.assertEqual(self.companion.read_bytes(), (REPOSITORY / "artifacts/BridgeTools/CameraPlus/CameraPlus.BridgeTools.dll").read_bytes())

    def assert_rejected_without_writes(self):
        before = snapshot(self.root)
        result = self.install()
        self.assertNotEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertIn("frozen", (result.stdout + result.stderr).lower())
        self.assertEqual(before, snapshot(self.root))

    def test_preserves_matching_frozen_files_and_directories(self):
        self.existing_install()
        (self.destination / "1.7/Assemblies/CameraPlus.dll").write_bytes(b"old 1.7 DLL")
        (self.destination / "1.7/stale.txt").write_bytes(b"stale active file")
        (self.destination / "About/About.xml").write_bytes(b"old metadata")
        (self.destination / "LoadFolders.xml").write_bytes(b"old load folders")
        before = {name: state for name, state in snapshot(self.destination).items()
                  if name != "." and name.split("/")[0] not in ("1.7", "About", "LoadFolders.xml")}
        result = self.install()
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        after = snapshot(self.destination)
        self.assertEqual(before, {name: after[name] for name in before})
        self.assertFalse((self.destination / "1.7/stale.txt").exists())
        self.assert_current_install()

    def test_changed_16_dll_rejects_without_writes(self):
        self.existing_install()
        (self.destination / "1.6/Assemblies/CameraPlus.dll").write_bytes(b"different frozen DLL")
        self.assert_rejected_without_writes()

    def test_missing_16_bundle_rejects_without_writes(self):
        self.existing_install()
        (self.destination / "1.6/Resources/Linux/effects").unlink()
        self.assert_rejected_without_writes()

    def test_extra_older_file_rejects_without_writes(self):
        self.existing_install()
        (self.destination / "1.5/Assemblies/unexpected.dll").write_bytes(b"extra frozen DLL")
        self.assert_rejected_without_writes()

    def test_changed_shared_resource_rejects_without_writes(self):
        self.existing_install()
        next((self.destination / "Resources").rglob("effects")).write_bytes(b"different shared resource")
        self.assert_rejected_without_writes()

    def test_fresh_install(self):
        result = self.install()
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assert_current_install()


if __name__ == "__main__":
    unittest.main(verbosity=2)
