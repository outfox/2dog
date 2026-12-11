---
title: WinUI 3
description: "Embed Godot in a Windows App SDK window."
tagline: "Learn how to embed Godot in a WinUI 3 app."
keywords: "embed Godot in WinUI 3, Windows App SDK"
---

# WinUI 3

The WinUI 3 host embeds Godot in a Windows App SDK window with a Pause/Resume
button.

![Illus. Diego Rago: a white anthro dog in a hacker hoodie and glasses walking their blue Godot robot dog](../img/2dog-harmony.png)
*(get cozy and embed Godot in a real UI framework)*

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

- Windows only.
- Godot reports `Engine.IsEmbeddedInEditor()` as `true` in this host.
- WinUI controls cannot overlap the game window. Use
  [Avalonia](/hosts/avalonia), [Qt Quick](/hosts/qt), or [MAUI](/hosts/maui) for
  overlays or a cross-platform UI.

See [WinUI 3 Configuration](/configuration/winui).
