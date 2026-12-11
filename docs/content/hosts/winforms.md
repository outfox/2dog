---
title: WinForms
description: "Embed Godot in a Windows Forms window."
tagline: "Learn how to embed Godot in a Windows Forms app."
keywords: "embed Godot in WinForms, Windows Forms"
---

# WinForms

The WinForms host embeds Godot in a Windows Forms window with a Pause/Resume button.

![Illus. Diego Rago: a white anthro dog in a hacker hoodie and glasses walking their blue Godot robot dog](../img/2dog-harmony.png)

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

- Windows only; Godot reports `Engine.IsEmbeddedInEditor()` as `true`.
- Controls cannot overlap the game window. Use [Avalonia](/hosts/avalonia), [Qt Quick](/hosts/qt), or [MAUI](/hosts/maui) for overlays or a cross-platform UI.

See [WinForms Configuration](/configuration/winforms).
