---
title: Editor Configuration
description: "MSBuild settings for the Editor host: its default Editor configuration, the editor native variant, and the game build it references."
tagline: "Learn how the Editor host picks its build configuration and engine variant."
---

# Editor Configuration

Set properties in `MyGame.editor/MyGame.editor.csproj`, which references your
game, `2dog.engine` and `2dog.godotsharp.editor`.
[Global settings](/configuration#properties) control the game directory, resource
import, and analyzers.

| Setting | Where | Default | Purpose |
| --- | --- | --- | --- |
| `Configuration` | `MyGame.editor/Directory.Build.props` | `Editor` | Build configuration when you pass no `-c`; your game builds in the same one |
| `TwoDogVariant` | `MyGame.editor.csproj` | `editor` | [Native variant](/build-variants) in every configuration, so `-c Debug` still opens the editor |

```bash
dotnet run --project MyGame.editor -c Debug
```

The default must be set in `Directory.Build.props`, because the .NET SDK reads
`Configuration` before the project file. That file also imports the nearest
`Directory.Build.props` above it, so your shared settings still apply.

See the [Editor host guide](/hosts/editor) for its arguments.
