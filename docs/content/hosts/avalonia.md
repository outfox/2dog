---
title: Avalonia
description: "Embed Godot in a cross-platform Avalonia window with controls over the game."
tagline: "Learn how to embed Godot in an Avalonia app, with your UI right on top."
keywords: "embed Godot in Avalonia, Avalonia UI"
---

# Avalonia

Use Avalonia to put desktop controls over a Godot game, including
translucent overlays. The `2dog.avalonia` package requires Avalonia 12.1
or later on Windows, Linux or macOS.

![Illustration by Diego Rago of Lucky sitting with an arm around Dogbot](../img/2dog-harmony.png)
*"How about we stay embed today?"*

## Run the Avalonia window {#use-it}

Start in the folder containing `project.godot`.

```bash
dnx 2dog add --avalonia
dotnet run --project MyGame.avalonia
```

Click **Pause** over the game. The status changes to **Paused**.
Click **Resume** to keep playing.

## Add an overlay {#customize-it}

Open `MyGame.avalonia/MainWindow.cs`. Look for `_pauseButton` to see
where to add another control and `OnPauseClicked` to see how a button
changes the session's `IsPaused` property.

`GodotSession` owns the engine and runs frames on the UI thread. `GodotControl`
displays the viewport and forwards input. UI event handlers can access game
state directly through `_session.Engine.Tree`.

## Publish the app {#publish-it}

```bash
dotnet publish MyGame.avalonia -c Release
```

## Limitations

IME composition and captured mouse input aren't supported yet.
See [Avalonia Configuration](/configuration/avalonia) for display settings.
