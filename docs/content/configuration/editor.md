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
dotnet run -c Debug --project MyGame.editor
```

To change the default, set `Configuration` in
`MyGame.editor/Directory.Build.props`. The .NET SDK reads that file before
the project file. The host also imports the nearest parent
`Directory.Build.props` so your shared settings still apply.

Leave `TwoDogVariant` set to `editor` in `MyGame.editor.csproj`. The host
needs the [editor engine](/build-variants) in every configuration. It
references the game, `2dog.engine` and `2dog.godotsharp.editor`.

## Build on Save

In **Editor Settings**, search for **Build on Save** and enable
`dotnet/build/build_on_save`. It's off by default.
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

Enable **Build on Save**, then start the editor from an interactive terminal
with the .NET 11 SDK.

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

## Update a game launched with Play (experimental)

Enable **Build on Save** and launch the editor with
`TWODOG_PLAY_HOT_RELOAD=1`. This example uses Nushell and the .NET 11 SDK.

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

Compiler errors leave the last working code active. If you change the
script structure or the editor rebuilds, the game keeps running its current
code. Stop and play again to load the new build. Restart the watch session
to resume in-place updates.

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
