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

## Run the window {#use-it}

On Windows, open a terminal in the folder containing `project.godot`.

```bash
dnx 2dog add --winui
dotnet run --project MyGame.winui
```

Click **Pause** in the toolbar. The button changes to **Resume**.
Click it again to continue playing.

## Connect a control to the game {#customize-it}

Open `MyGame.winui/MainWindow.cs` and find `OnPauseClicked`. The
handler sets `_engine!.Tree.Paused` to pause gameplay. Your own button
handlers can also access `_engine.Tree` directly because the UI thread
runs Godot's frames.

## Publish for Windows {#publish-it}

The generated app runs unpackaged. You can distribute it without MSIX.

```bash
dotnet publish MyGame.winui -c Release
```

## Limitations

If your game checks `Engine.IsEmbeddedInEditor()`, it returns `true` in
this host too.

See [WinUI 3 Configuration](/configuration/winui).
