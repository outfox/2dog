# Run a game with compiled GDScript

Use `WholeGame` to try the compiler on a copy of a Godot game. The test
host loads scenes and assets from the folder you specify at build time.
It writes saves as the game would.

## Prepare a copy

1. Build the local 2dog packages.
2. Copy the game, including its `.godot` import cache and the native
   libraries for its GDExtensions.
3. Give the copy a different project name in `project.godot` so Godot
   uses a separate default save folder. If the game uses a custom save
   path, change that too.
4. Open the copy in the editor and let it finish importing. The test host
   skips automatic import.

For `furryjam1`, leave Tweens.gd enabled. You can disable the optional
Script IDE plugin in the copy if it reports errors when the build runs
the editor without a window.

## Build and run

In Nushell on Windows, run these commands from the 2dog repository root.
Set `game` to the absolute path of the copy's folder containing
`project.godot`.

```nu
let game = 'D:\Temp\furryjam1\godot'
dotnet build tests/gdscript-compiler/WholeGame/WholeGame.csproj -c Release $"-p:GameProjectDir=($game)"
let exe = './tests/gdscript-compiler/WholeGame/bin/Release/net10.0/WholeGame.exe'
^$exe --windowed --resolution 880x880 --audio-driver Dummy
```

The build produces `WholeGame.Scripts.dll`. Godot loads addons as usual.
Rebuild after editing scripts or moving the copy.

## Run the furryjam1 playthrough

Use the same Nushell session. Choose the first command to run without a
window or the second to watch the game.

```nu
^$exe --smoke-furryjam1 --headless
^$exe --smoke-furryjam1 --windowed --resolution 880x880 --disable-vsync
```

Both commands use dummy audio and a fixed 60 Hz simulation. The test
starts a new game, sends movement keys through the viewport and checks
the compiled levels in order. If a puzzle or its controls change, update
the route in `Program.cs`.

A successful run reaches the Thank You screen, returns to the main menu
and shuts down without engine, script or shader errors. Look for this
line after shutdown.

```text
PASS compiled game through credits and return to menu, clean shutdown
```
