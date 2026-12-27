"""Exercise the actual SDK update agent against a disposable editor project."""

import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import threading


here = Path(__file__).resolve().parent
with tempfile.TemporaryDirectory(dir=here.parent) as tmp:
    host = Path(tmp)
    if "--template-sdk" in sys.argv:
        shutil.copy(here.parents[1] / "templates/twodog/global.json", host)
    project = host / "ReloadProject"
    project.mkdir()
    for name in ("Program.cs", "NativeEditorLifecycleSmoke.csproj", "project.godot"):
        shutil.copy(here / name, host)
    for file in (here / "ReloadProject").glob("*.cs*"):
        shutil.copy(file, project)
    (project / ".watch-smoke").touch()
    # Break the watcher mid-session: the editor, its unsaved state and a running game must survive.
    failure = "--watch-failure" in sys.argv
    if failure:
        (project / ".watch-failure").touch()
    play = "--play" in sys.argv
    if play:
        # Match a real editor project so Godot doesn't migrate the SDK during the first Play build.
        csproj = project / "ReloadProject.csproj"
        csproj.write_text(csproj.read_text().replace('Sdk="Microsoft.NET.Sdk"', 'Sdk="Godot.NET.Sdk/4.8.0"'))
        (project / "Play.tscn").write_text("""[gd_scene format=3]
[ext_resource type="Script" path="res://ReloadNode.cs" id="1"]
[node name="Game" type="Node2D"]
script = ExtResource("1")
""")
    # Exercise both a plain launch and explicit opt-in with a lookalike argument after Godot's separator.
    # Rider can run the Debug apphost, which stays locked for the whole watch session on Windows.
    args = ["-c", "Debug"] if "--template-sdk" in sys.argv else [
        "-c", "Editor", "--", "--hot-reload", "--", "--no-hot-reload"]
    env = dict(os.environ, TwoDogVariant="editor", DOTNET_CLI_UI_LANGUAGE="en", MSBUILDDISABLENODEREUSE="1")
    env.pop("TWODOG_PLAY_HOT_RELOAD", None)
    if "--template-sdk" in sys.argv:
        # Match Rider Run with runtime updates enabled but no attached debugger.
        subprocess.run(["dotnet", "run", *args], cwd=host, check=True, timeout=120,
                       env=dict(env, DOTNET_MODIFIABLE_ASSEMBLIES="debug", TWODOG_TEST_IDE="1"))
    with subprocess.Popen(
        ["dotnet", "run", *args],
        cwd=host, env=env,
        stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, errors="replace",
    ) as watch:
        timeout = threading.Timer(180 if play else 120, watch.kill)
        timeout.start()
        try:
            passed = explained = False
            for line in watch.stdout:
                print(line, end="", flush=True)
                if "EDITOR_READY_FOR_BUILDS" in line:
                    dll = project / ".godot/mono/temp/bin/Debug/ReloadProject.dll"
                    stamp = dll.stat().st_mtime_ns
                    # Change generated assembly attributes without changing the DLL loaded by Godot.
                    try:
                        for command in (
                            ["build", "--no-restore", "--output", host / "bin/other", "-p:Version=2.3.4"],
                            ["build", "--no-restore"],
                            ["msbuild", "-t:GenerateAssemblyInfo", "-p:DesignTimeBuild=true", "-p:Version=3.4.5"],
                        ):
                            subprocess.run(["dotnet", *command], cwd=project, env=env, check=True, timeout=60)
                            if dll.stat().st_mtime_ns != stamp:
                                raise RuntimeError("External build replaced the loaded game DLL")
                    finally:
                        (project / ".godot/builds-done").touch()
                explained |= "An unexpected error occurred: System.IO.IOException" in line
                if explained and "The app keeps running" in line:
                    (project / ".godot/watch-stopped").touch()
                if "EDITOR_HOT_RELOAD_PASSED" in line:
                    passed = True
            if watch.wait() != 0 or not passed:
                raise SystemExit(1)
        finally:
            timeout.cancel()
