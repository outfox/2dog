---
title: WinForms
description: "Embed Godot in a Windows Forms window."
tagline: "Learn how to embed Godot in a Windows Forms app."
keywords: "embed Godot in WinForms, Windows Forms"
---

# WinForms

Run Godot in a Windows Forms window with a **Pause/Resume** button.
Place your controls beside the game. If you need controls over the game,
use [Avalonia](/hosts/avalonia), [Qt Quick](/hosts/qt) or [MAUI](/hosts/maui).

![Illustration by Diego Rago of Lucky sitting with an arm around Dogbot](../img/2dog-harmony.png)
*"How about we stay embed today?"*

## Use It

On Windows, run from your Godot project directory:

```bash
dnx 2dog add --winforms
dotnet run --project MyGame.winforms
```

## Customize It

Edit the generated form to add controls. Its UI thread runs Godot frames, so event handlers can access the scene tree directly through `_engine.Tree`.

## Publish It

```bash
dotnet publish MyGame.winforms -c Release -r win-x64
```

## Limitations

This host runs on Windows. If your game checks whether Godot is embedded
in the editor, `Engine.IsEmbeddedInEditor()` also returns `true` here.

See [WinForms Configuration](/configuration/winforms).
