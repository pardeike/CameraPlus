#!/usr/bin/env python3
"""Run CameraPlus builds quietly and cancel their subprocess groups together."""

from pathlib import Path
import os
import signal
import subprocess
import sys
import tempfile


def main():
    repository = Path(__file__).resolve().parent.parent
    arguments = sys.argv[1:]
    install_tests = arguments[:1] == ["--test-install"]
    if install_tests:
        if len(arguments) != 1:
            print("Disposable install checks take no arguments.", file=sys.stderr)
            return 2
        command = [sys.executable, str(repository / "scripts/test_install.py")]
        step = "disposable install checks"
    else:
        configuration = [] if any(item in ("-c", "--configuration") or item.startswith("--configuration=") for item in arguments) else ["-c", "Release"]
        command = ["dotnet", "build", "Source/CameraPlus.csproj", *configuration, "--nologo", *arguments]
        step = "build and package"
    logs = repository / "artifacts/logs"
    logs.mkdir(parents=True, exist_ok=True)
    process = None
    def cancel(*_):
        raise KeyboardInterrupt

    signal.signal(signal.SIGTERM, cancel)
    with tempfile.NamedTemporaryFile(mode="w", prefix="build-", suffix=".log", dir=logs, delete=False) as log:
        try:
            process = subprocess.Popen(command, cwd=repository, stdout=log, stderr=subprocess.STDOUT, start_new_session=True)
            status = process.wait()
            if status:
                raise RuntimeError(f"exit status {status}")
        except KeyboardInterrupt:
            if process is not None:
                try:
                    os.killpg(process.pid, signal.SIGTERM)
                    process.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    os.killpg(process.pid, signal.SIGKILL)
                    process.wait()
                except ProcessLookupError:
                    pass
            print(f"failed: {step} cancelled\nlog: {log.name}", file=sys.stderr)
            return 130
        except (OSError, RuntimeError) as error:
            log.flush()
            lines = Path(log.name).read_text(errors="replace").splitlines()
            print(f"failed: {step}: {error}", file=sys.stderr)
            diagnostics = [line for line in lines if any(word in line.lower() for word in ("error", "failed", "expects", "unrecognized", "exception"))]
            print("\n".join(diagnostics[:20] or lines[-25:]), file=sys.stderr)
            print(f"log: {log.name}", file=sys.stderr)
            return 1
    print("ok")
    return 0


if __name__ == "__main__":
    sys.exit(main())
