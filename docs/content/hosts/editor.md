---
title: Editor
description: "Open the Godot editor on your project from a .NET host that always passes --editor and builds in the Editor configuration."
tagline: "Learn how to open the Godot editor on your C# project from dotnet run."
keywords: "Godot editor from .NET, Godot C# editor host, dotnet run Godot editor"
---

# Editor

Open your project in the Godot editor from your .NET solution. The Editor
host lets you [see C# tooltips in the Inspector](/configuration/new-tricks/inspector-docs)
and reload scripts with **Build** on Windows, Linux and macOS.

## Open your project {#use-it}

In the folder containing `project.godot`, add the host once.

```bash
dnx 2dog add --editor
```

Start the editor from your IDE or run the host from the same directory.

```bash
dotnet run --project MyGame.editor
```

The current template starts `dotnet watch` automatically on a plain launch.
Save a C# method change to try it in the editor or a game started with
**Play**. [Build on Save](/configuration/editor#build-on-save) handles
changes that require a full assembly reload in the editor.

For background builds alone, run the following command. Use
`--no-hot-reload` instead if you prefer the **Build** button.

```bash
dotnet run --project MyGame.editor -- --build-on-save
```

In [Rider](/configuration/editor#rider), select the **.NET Project**
configuration for `MyGame.editor`. The host defers to the debugger or
Rider's active Hot Reload agent. See [reload options](/configuration/editor#reload-options)
to update an existing host. To check a tooltip, select the node that
uses the script and hover over the exported property.

When you click **Play**, the editor starts a second copy of the host.
The `--editor-pid` argument tells that copy to run the game.

## Open the project manager

Pass Godot arguments after `--`.

```bash
dotnet run --project MyGame.editor -- --project-manager
```

The host adds `--editor` by default. It honors an explicit `-e`, `--editor`,
`-p` or `--project-manager` before Godot's own `--` separator.

## Customize startup {#customize-it}

Edit `MyGame.editor/Program.cs` to add startup code. After `engine.Start()`,
check `Godot.Engine.IsEditorHint()` before using `EditorInterface`. Editor
singletons aren't available in the project manager.

The host normally builds in `Editor`. Passing `-c` changes the host build,
but the host still loads the [editor engine](/build-variants#editor-variants).
The game builds in `Debug`, which defines `TOOLS` and matches the output
folder used by **Build**. See [Editor Configuration](/configuration/editor)
if your changes don't appear after rebuilding.

To publish a playable desktop build, use the [generic host](/hosts/generic).
The Editor host has no publish setup.
