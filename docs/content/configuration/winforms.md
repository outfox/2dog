---
title: WinForms Configuration
description: "MSBuild settings for WinForms hosts: Windows targeting, pack export, runtime bundling, and trimming limitations."
tagline: "Learn how to configure Godot in your Windows Forms app."
---

# WinForms Configuration

If the game and the form scale differently, check the following
properties in `MyGame.winforms/MyGame.winforms.csproj`. Keep the generated
`app.manifest` beside the project file.

```xml
<PropertyGroup>
  <ApplicationHighDpiMode>SystemAware</ApplicationHighDpiMode>
  <ApplicationManifest>app.manifest</ApplicationManifest>
</PropertyGroup>
```

The [WinForms host](/hosts/winforms) targets `net10.0-windows` by default
and sets `UseWindowsForms` to `true`.

## Publish for Windows

Build `MyGame.winforms.csproj` for Windows x64. If you want to precompile
the host, use [ReadyToRun](/configuration#readytorun). WinForms doesn't
support trimming or Native AOT.

```bash
dotnet publish MyGame.winforms -c Release -r win-x64
```

See [desktop publishing](/configuration#desktop-publishing) for other
packaging options. [Global settings](/configuration#properties) control
the game directory, resource import, analyzers and engine variant.
