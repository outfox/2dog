---
title: WinUI 3
description: "Embed Godot in a Windows App SDK window."
tagline: "Learn how to embed Godot in a WinUI 3 app."
keywords: "embed Godot in WinUI 3, Windows App SDK"
---

# WinUI 3

Run Godot in a WinUI 3 window with a **Pause/Resume** button.
Place your controls beside the game. If you need controls over the game,
use [Avalonia](/hosts/avalonia), [Qt Quick](/hosts/qt) or [MAUI](/hosts/maui).

![Illustration by Diego Rago of Lucky sitting with an arm around Dogbot](../img/2dog-harmony.png)
*"How about we stay embed today?"*

## Use It

On Windows, run these commands from your Godot project directory:

```bash
dnx 2dog add --winui
dotnet run --project MyGame.winui
```

## Customize It

Edit the generated host to add controls. Its UI thread runs Godot frames, so
event handlers can access the scene tree directly through `_engine.Tree`. The
app runs unpackaged without an MSIX package.

## Publish It

```bash
dotnet publish MyGame.winui -c Release
```

## Limitations

This host runs on Windows. If your game checks whether Godot is embedded
in the editor, `Engine.IsEmbeddedInEditor()` also returns `true` here.

See [WinUI 3 Configuration](/configuration/winui).
