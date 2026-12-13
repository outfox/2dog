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

## Run the form {#use-it}

On Windows, open a terminal in the folder containing `project.godot`.

```bash
dnx 2dog add --winforms
dotnet run --project MyGame.winforms
```

Click **Pause** in the toolbar. The button changes to **Resume**.
Click it again to continue playing.

## Connect a control to the game {#customize-it}

Open `MyGame.winforms/MainForm.cs` and find `OnPauseClicked`. The
handler sets `_engine!.Tree.Paused` to pause gameplay. Your own button
handlers can also access `_engine.Tree` directly because the UI thread
runs Godot's frames.

## Publish for Windows {#publish-it}

```bash
dotnet publish MyGame.winforms -c Release -r win-x64
```

## Limitations

If your game checks `Engine.IsEmbeddedInEditor()`, it returns `true` in
this host too.

See [WinForms Configuration](/configuration/winforms).
