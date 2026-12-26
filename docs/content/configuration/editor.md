---
title: Editor Configuration
description: "The Editor host normally builds in Editor and reloads a Debug build of the game."
tagline: "Find out why your C# changes might be missing after a rebuild."
---

# Editor Configuration

The [Editor host](/hosts/editor) builds your game in `Debug` so the editor
can reload your scripts when you click **Build**. The host itself normally
builds in `Editor`. You can change one without changing the other.

## Build the host

To debug the host for one session, run this from your game directory.
It still opens the Godot editor.

```bash
dotnet run -c Debug --project MyGame.editor -- --no-hot-reload
```

To change the default, set `Configuration` in
`MyGame.editor/Directory.Build.props`. The .NET SDK reads that file before
the project file. The host also imports the nearest parent
`Directory.Build.props` so your shared settings still apply.

Leave `TwoDogVariant` set to `editor` in `MyGame.editor.csproj`. The host
needs the [editor engine](/build-variants) in every configuration. It
references the game, `2dog.engine` and `2dog.godotsharp.editor`.

## Reload options

The current editor template starts `dotnet watch` for a plain launch
or an explicit `--editor` or `-e`. It runs the watched host in `Debug`,
enables Build on Save for that session and stops the watcher when the
editor closes. The original host acts as the launcher.

| Command | What happens when you save C# |
| --- | --- |
| `dotnet run --project MyGame.editor` | Try an in-place update, then fall back to a build. |
| `dotnet run --project MyGame.editor -- --build-on-save` | Build and reload the game assembly in the editor. |
| `dotnet run --project MyGame.editor -- --no-hot-reload` | Wait for you to click **Build**. |
| `dotnet run --project MyGame.editor -- --hot-reload --verbose` | Start the watcher even with extra Godot options. |

These switches leave your editor preferences alone. Put them before
Godot's own `--` separator. Extra Godot options such as `--headless` skip
automatic watch and respect your Build on Save preference.
Play and the project manager never start another
watcher. The host also recognizes an existing `dotnet watch` session.

Set `watchByDefault: false` in the host's `Program.cs` to make
`--hot-reload` opt-in. Existing hosts keep their startup code when you
update packages. To adopt the switches, rename your existing `Main` to
`RunEditor` and add this entry point, substituting your host's directory.
Keep `[STAThread]` on the entry point.

```csharp
[STAThread]
private static int Main(string[] args)
{
    var project = Path.Combine(twodog.Engine.ResolveProjectDir(), "MyGame.editor");
    return twodog.EditorHotReload.Run(args, project, RunEditor, watchByDefault: true);
}
```

## Rider

Select the **.NET Project** configuration for `MyGame.editor` in Rider.
Opening the solution or editing a script in Rider leaves an already
running editor in charge of its own reload session.

- **Debug** keeps the debugger attached to the original editor process.
- **Run** with Rider Hot Reload enabled uses Rider's update agent. Apply
  changes in Rider. Rider may rebuild a game loaded by Godot. This keeps
  the native node and compatible exported values but recreates the C#
  object. In both modes the host skips automatic builds and `dotnet watch`,
  even if you pass `--hot-reload`.
- **Run** with Rider Hot Reload disabled starts the SDK watcher on a plain
  launch. The watched host builds under `bin/watch` so Windows can keep
  the launcher's executable open. The game still builds in `Debug`.

To use automatic assembly rebuilds with the debugger, pass
`--build-on-save` in **Program arguments**. The host switches only control
2dog. Rider's own Hot Reload settings are under **Build, Execution,
Deployment → Hot Reload**. For in-place updates in a game launched
with **Play**, use the SDK watcher.

## Build on Save

For one session use `--build-on-save`. For a persistent preference in hosts
without a session override, search **Editor Settings** for **Build on Save**
and enable `dotnet/build/build_on_save`. This setting defaults to off.
Save a C# script in Godot or your IDE. The editor
builds the game in `Debug` in the background. If you save again during
the build, the editor queues one more build for the latest changes.

Try changing a method on a `[Tool]` node or adding an `[Export]` property.
The editor reloads the game assembly and restores compatible values on
the existing nodes. Managed instances are recreated. Use
`ISerializationListener` for state that needs custom handling.
If compilation fails, the previous code stays active. Check the **MSBuild**
panel, fix the error and save again.

The watcher covers `.cs`, `.csproj`, `.props` and `.targets` files under the
game folder, excluding `.godot`, `.git`, `bin` and `obj`. Use **Build** for
changes outside that folder. Restart the editor for changes to the host
itself. A game already running through **Play** runs in a separate process.

## In-place C# updates (experimental)

The launcher answers **Never** when the SDK offers to restart after an
unsupported edit. Save your scenes before changing project files or the
editor host. If you start the watcher yourself, use an interactive terminal
and enable **Build on Save** in older hosts.

```bash
dotnet watch --project MyGame.editor -c Debug run
```

Change a method body on a single `[Tool]` script and save. The SDK can
update the method on the existing managed instance. Godot queues a redraw
for canvas items in open scenes. Constructors and `_Ready` do not run again.

**Choose Never (v) if the SDK asks to restart.** A process restart can lose
unsaved work. Avoid `--non-interactive` and automatic restarts. Save your
scenes before editing project files or the editor host.

Godot allows up to ten seconds for the first SDK update while the compiler
loads the game, then three seconds for later edits. Changes outside
method bodies, multiple files in one save, and missing updates fall back
to the normal Debug build. Compiler errors leave the last working code
active. Once fallback starts, Build on Save continues with full assembly
reloads. Restart the watch session when you want in-place updates again.

If the terminal shows an error followed by `2dog: dotnet watch stopped`,
the SDK watcher has quit. This can happen when another program locks a
source file. The editor stays open and keeps your unsaved work. Saving a
C# file now rebuilds and reloads the game assembly. To get in-place updates
back, save your scenes and restart the editor.

If you started `dotnet watch` yourself, the same error can close the editor
before you save your scenes.

A `HotReloadException` in Godot's output means that your code called a
lambda or local function that an edit removed. That call fails, but the
editor keeps running.

## Update a game launched with Play (experimental)

The automatic watcher enables Play updates by default. Set
`TWODOG_PLAY_HOT_RELOAD=0` to keep updates in the editor. For a manually
started watcher, opt in explicitly. This example uses Nushell.

```nu
with-env { TWODOG_PLAY_HOT_RELOAD: "1" } {
    dotnet watch --project MyGame.editor -c Debug run
}
```

Press **Play**, change a method body on a C# node and save. The game
applies the update between frames and queues a redraw. Existing nodes and
their fields stay alive. Choose **Never (v)** if the SDK offers to restart.

The editor forwards updates to local Play processes over a same-user pipe.
Both processes must have loaded the same build of the game assembly.
This prototype reads the .NET SDK's internal update cache, so it can stop
working with a different SDK. It doesn't update separately launched games.

Compiler errors leave the last working code active. The game also keeps
running its current code if you change the script structure, the editor
rebuilds or the automatic watcher stops. Stop and play again to load the
new build. Restart the watch session to resume in-place updates.

## Reload game scripts

If **Build** succeeds but your script still behaves as it did before,
compare the game's output directory with the path in `Program.cs`.
Both should point to `.godot/mono/temp/bin/Debug` under the game folder.

| File in `MyGame.editor` | What to check |
| --- | --- |
| `MyGame.editor.csproj` | The game's `ProjectReference` sets `SetConfiguration` to `Configuration=Debug`. |
| `Program.cs` | `ProjectAssemblyDir` uses the game directory from `Engine.ResolveProjectDir()`. |

Keep `ReferenceOutputAssembly="false"` on the game reference. Otherwise
the host can load a second copy that stays in use after the rebuild.

If the editor host defines its own Godot scripts, enable
[Godot source generators](/configuration#godot-source-generators) in
`MyGame.editor.csproj`. Keep the game reference build-only.
