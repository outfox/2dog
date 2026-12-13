---
title: Editor Configuration
description: "MSBuild settings for the Editor host: its default Editor configuration, the editor native variant, and the Debug game build it reloads."
tagline: "Learn how the Editor host picks its build configuration and engine variant."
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

## Reload game scripts

If **Build** succeeds but you still see the old behavior, check that the
host loads the game from the directory where Godot built it.

| File in `MyGame.editor` | What to check |
| --- | --- |
| `MyGame.editor.csproj` | The game's `ProjectReference` sets `SetConfiguration` to `Configuration=Debug`. |
| `Program.cs` | `ProjectAssemblyDir` points to `.godot/mono/temp/bin/Debug` under the game directory. |

Keep `ReferenceOutputAssembly="false"` on the game reference. Otherwise
the host can load a second copy that stays in use after the rebuild.

See [Global settings](/configuration#properties) for the game directory,
resource import and analyzers.
