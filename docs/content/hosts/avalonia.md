---
title: Avalonia
description: "Embed Godot in a cross-platform Avalonia window with controls over the game."
tagline: "Learn how to embed Godot in an Avalonia app, with your UI right on top."
keywords: "embed Godot in Avalonia, Avalonia UI"
---

# Avalonia

The Avalonia host uses `2dog.avalonia` to embed Godot in a cross-platform
desktop window. Avalonia controls can overlap the game, including translucent
overlays.

![Illus. Diego Rago: a white anthro dog in a hacker hoodie and glasses walking their blue Godot robot dog](../img/2dog-harmony.png)
*(get cozy and embed Godot in a real UI framework)*

## Use It

Run these commands from your Godot project directory:

```bash
dnx 2dog add --avalonia
dotnet run --project MyGame.avalonia
```

## Customize It

`GodotSession` owns the engine and runs frames on the UI thread. `GodotControl`
displays the viewport and forwards input. UI event handlers can access game
state directly through `session.Engine.Tree`.

## Publish It

```bash
dotnet publish MyGame.avalonia -c Release
```

## Requirements

- Avalonia 12.1 or later on Windows, Linux, or macOS.

## Limitations

- IME composition and captured mouse input are not supported yet.

See [Avalonia Configuration](/configuration/avalonia).
