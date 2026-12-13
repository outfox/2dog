---
title: Editor Configuration
description: "MSBuild settings for the Editor host: its default Editor configuration, the editor native variant, and the Debug game build it reloads."
tagline: "Learn how the Editor host picks its build configuration and engine variant."
---

# Editor Configuration

The [Editor host](/hosts/editor) builds in `Editor` by default. It builds your
game in `Debug` so Godot can reload your scripts when you click **Build**.

## Build the host

To run the host in `Debug` for one session, pass `-c Debug` from your game
directory. This still opens the Godot editor.

```bash
dotnet run -c Debug \
  --project MyGame.editor
```

Two settings in the `MyGame.editor` folder control the host build.

- **`Configuration`** defaults to `Editor` in `Directory.Build.props`.
  Change the default here because the .NET SDK reads it before the project
  file. The host also imports the nearest parent `Directory.Build.props` so
  your shared settings still apply.

- **`TwoDogVariant`** selects the [native engine variant](/build-variants).
  `MyGame.editor.csproj` sets it to `editor` for every build configuration.
  The project references your game, `2dog.engine` and `2dog.godotsharp.editor`.

## Reload game scripts

The host builds the game and loads it from the same directory that Godot's
**Build** button writes to. Keep these two settings in sync.

- **`SetConfiguration`** on the game's `ProjectReference` in
  `MyGame.editor.csproj` sets `Configuration=Debug` for the game, even when
  the host builds in `Editor`.

- **`ProjectAssemblyDir`** in `Program.cs` tells Godot where to load the
  game assembly. It defaults to `.godot/mono/temp/bin/Debug` under your game
  directory.

The game reference also sets `ReferenceOutputAssembly="false"` so the host
doesn't load a second copy of the game. That copy would stay in use after
a rebuild.

See [Global settings](/configuration#properties) for the game directory,
resource import, and analyzers, and the [Editor host guide](/hosts/editor)
for command-line arguments.
