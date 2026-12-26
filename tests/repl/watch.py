"""Verify that a listening REPL keeps its session and live node across a C# save and a failed watcher."""

import argparse
import os
from pathlib import Path
import shutil
import subprocess
import tempfile


root = Path(__file__).resolve().parents[2]
fixture = root / "tests/editor-lifecycle-smoke"
demo = root / "demos/showcase/showcase.repl"
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("configuration", nargs="?", choices=("Editor", "Debug"), default="Editor")
parser.add_argument("--template-sdk", action="store_true")
args = parser.parse_args()
with tempfile.TemporaryDirectory(dir=root / "tests") as tmp:
    host = Path(tmp)
    if args.template_sdk:
        shutil.copy(root / "templates/twodog/global.json", host)
    game = host / "ReloadProject"
    game.mkdir()
    shutil.copy(fixture / "project.godot", game)
    for file in (fixture / "ReloadProject").glob("*.cs*"):
        shutil.copy(file, game)
    for file in ("app.manifest", "2dog.ico"):
        shutil.copy(demo / file, host)
    (host / "Program.cs").write_text((demo / "Program.cs").read_text().replace("showcase", "ReloadProject"))
    project = (demo / "showcase.repl.csproj").read_text().replace("showcase", "ReloadProject")
    project = project.replace("../ReloadProject.csproj", "ReloadProject/ReloadProject.csproj")
    project = project.replace("<GodotProjectDir>..", "<GodotProjectDir>ReloadProject")
    project = project.replace("<ItemGroup>", '<ItemGroup><Compile Remove="ReloadProject/**/*.cs" />', 1)
    (host / "Smoke.csproj").write_text(project)
    commands = """
var node = new ReloadNode { Value = 73 }; root.AddChild(node);
var id = node.GetInstanceId();
var path = ProjectSettings.GlobalizePath("res://ReloadNode.cs");
if (node.Revision() != 1) throw new Exception("Wrong initial revision");
System.IO.File.WriteAllText(path, System.IO.File.ReadAllText(path).Replace("=> 1;", "=> 2;"));
for (int i = 0; i < 300 && node.Revision() == 1; i++) await System.Threading.Tasks.Task.Delay(100);
if (node.Revision() == 2 && node.GetInstanceId() == id && node.Value == 73) System.Console.WriteLine("REPL_HOT_RELOAD_PASSED");
await System.Threading.Tasks.Task.Delay(2000);
{
    // One submission, so the file is locked before the watcher reads it.
    System.IO.File.AppendAllText(path, "// Locked");
    using var locked = System.IO.File.Open(path, System.IO.FileMode.Open, System.IO.FileAccess.ReadWrite, System.IO.FileShare.None);
    await System.Threading.Tasks.Task.Delay(2500);
}
await System.Threading.Tasks.Task.Delay(6000);
if (node.Revision() == 2 && node.GetInstanceId() == id && node.Value == 73) System.Console.WriteLine("REPL_SURVIVED_WATCHER");
:exit
"""
    result = subprocess.run(
        ["dotnet", "run", "-c", args.configuration, "--", "--headless", "--audio-driver", "Dummy",
         "--repl-empty", "--repl-listen", f"repl-watch-{os.getpid()}"],
        cwd=host, input=commands, text=True, errors="replace", timeout=150,
        stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
        env=dict(os.environ, MSBUILDDISABLENODEREUSE="1"),
    )
    print(result.stdout)
    # The SDK's error and the launcher's message must both show up while the session is still running.
    steps = ("REPL_HOT_RELOAD_PASSED", "An unexpected error occurred: System.IO.IOException", "The app keeps running",
             "REPL_SURVIVED_WATCHER")
    found = [result.stdout.find(step) for step in steps]
    if result.returncode or -1 in found or found != sorted(found):
        raise SystemExit(1)
