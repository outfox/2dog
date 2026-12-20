# Running a game with compiled GDScript

Build the host against a separate, imported copy of the game. Keep the project's
`.godot` import cache and the native libraries for its GDExtensions. Give the
copy its own project name in `project.godot` to isolate the default save folder.
For furryjam1, keep Tweens.gd enabled. The Script IDE plugin is optional and
can report errors when the build starts the editor without a window.

From the repository root, with the local 2dog packages built, set the absolute
path to the folder containing `project.godot`. For example, in Nushell on Windows

```nu
let game = 'D:\Temp\furryjam1\godot'
dotnet build tests/gdscript-compiler/WholeGame/WholeGame.csproj -c Release $"-p:GameProjectDir=($game)"
let exe = './tests/gdscript-compiler/WholeGame/bin/Release/net10.0/WholeGame.exe'
^$exe --windowed --resolution 880x880
```

The scripts project compiles gameplay code into `WholeGame.Scripts.dll`.
The host loads scenes and assets from the directory recorded at build time.
Rebuild after editing scripts or moving the project. Addons keep using Godot's
normal loader.

## Testing furryjam1

```nu
^$exe --smoke-furryjam1 --headless
^$exe --smoke-furryjam1 --windowed --resolution 880x880 --disable-vsync
```

Both runs use dummy audio and a fixed 60 Hz simulation. The test activates New
Game, sends movement keys through the viewport, and checks the compiled levels
in order. It waits for the Thank You screen and a fresh main menu, then checks
for engine, script and shader errors through shutdown. The routes depend on
the current puzzle layouts and controls.
