"""Exercise the actual SDK update agent against a disposable editor project."""

import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import threading


here = Path(__file__).resolve().parent
with tempfile.TemporaryDirectory(dir=here.parent) as tmp:
    host = Path(tmp)
    project = host / "ReloadProject"
    project.mkdir()
    for name in ("Program.cs", "NativeEditorLifecycleSmoke.csproj", "project.godot"):
        shutil.copy(here / name, host)
    for file in (here / "ReloadProject").glob("*.cs*"):
        shutil.copy(file, project)
    (project / ".watch-smoke").touch()
    with subprocess.Popen(
        ["dotnet", "watch", "run", "--", "--watch", str(project)],
        cwd=host,
        env=dict(os.environ, TwoDogVariant="editor", DOTNET_CLI_UI_LANGUAGE="en",
                 DOTNET_WATCH_RESTART_ON_RUDE_EDIT="false", MSBUILDDISABLENODEREUSE="1"),
        stdin=subprocess.PIPE,
        stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, errors="replace",
    ) as watch:
        timeout = threading.Timer(120, watch.kill)
        timeout.start()
        try:
            # Decline SDK restarts so Godot can restore state on a full assembly reload.
            watch.stdin.write("v\n")
            watch.stdin.flush()
            passed = False
            for line in watch.stdout:
                print(line, end="", flush=True)
                if "EDITOR_HOT_RELOAD_PASSED" in line:
                    passed = True
                if "Exited" in line or "Waiting for a file to change" in line:
                    break
            if not passed:
                raise SystemExit(1)
        finally:
            timeout.cancel()
            watch.terminate()
