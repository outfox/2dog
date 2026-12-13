---
title: Editor Configuration
description: "MSBuild settings for the Editor host: its default Editor configuration, the editor native variant, and the Debug game build it reloads."
tagline: "Learn how the Editor host picks its build configuration and engine variant."
---

# Editor Configuration

Set properties in `MyGame.editor/MyGame.editor.csproj`, which references your
game, `2dog.engine` and `2dog.godotsharp.editor`.
[Global settings](/configuration#properties) control the game directory, resource
import, and analyzers.

| Setting | Where | Default | Purpose |
| --- | --- | --- | --- |
| `Configuration` | `MyGame.editor/Directory.Build.props` | `Editor` | The host's build configuration when you pass no `-c` |
| `TwoDogVariant` | `MyGame.editor.csproj` | `editor` | [Native variant](/build-variants) in every configuration, so `-c Debug` still opens the editor |
| `SetConfiguration` | Game `ProjectReference` | `Configuration=Debug` | The game's build configuration, the one the editor's **Build** button uses |
| `ProjectAssemblyDir` | `Program.cs` | `.godot/mono/temp/bin/Debug` | Where Godot loads the game from, so rebuilds reload it |

```bash
dotnet run --project MyGame.editor -c Debug
```

The default must be set in `Directory.Build.props`, because the .NET SDK reads
`Configuration` before the project file. That file also imports the nearest
`Directory.Build.props` above it, so your shared settings still apply.

The game reference sets `ReferenceOutputAssembly="false"`, so the host never
loads its own copy of the game. A copy loaded by host code would stay in use
after a rebuild.

See the [Editor host guide](/hosts/editor) for its arguments.
