---
title: Editor
description: "Open the Godot editor on your project from a .NET host that always passes --editor and builds in the Editor configuration."
tagline: "Learn how to open the Godot editor on your C# project from dotnet run."
keywords: "Godot editor from .NET, Godot C# editor host, dotnet run Godot editor"
---

# Editor

The Editor host is a console application that opens the Godot editor on your
project, on Windows, Linux, or macOS. It runs the same engine as the
[generic host](/hosts/generic), with two differences:

- It always passes `--editor` to Godot, unless your arguments before a bare `--`
  already pick a mode with `-e`, `--editor`, `-p` or `--project-manager`.
- It builds itself and your game in the `Editor` configuration unless you pass
  `-c`, and loads the [editor variant](/build-variants#editor-variants) of the
  engine in every configuration.

It also shows your C# docs as inspector tooltips; see
[C# Docs in the Inspector](/configuration/new-tricks/inspector-docs).

## Use It

Run these commands from your Godot project directory:

```bash
dnx 2dog add --editor
dotnet run --project MyGame.editor
```

Pass Godot arguments after `--`. To open the project manager instead:

```bash
dotnet run --project MyGame.editor -- --project-manager
```

## Customize It

Edit `MyGame.editor/Program.cs` to change the arguments or add startup code.
Editor singletons such as `EditorInterface` are available after `engine.Start()`,
except in the project manager; check `Godot.Engine.IsEditorHint()` first. See
[Engine](/api/engine) for the frame loop API.

The editor host is a development tool, so it has no publish setup. See
[Editor Configuration](/configuration/editor).
