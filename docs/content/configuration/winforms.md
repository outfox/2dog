---
title: WinForms Configuration
description: "MSBuild settings for WinForms hosts: Windows targeting, pack export, runtime bundling, and trimming limitations."
tagline: "Learn how to configure Godot in your Windows Forms app."
---

# WinForms Configuration

Keep `ApplicationHighDpiMode` set to `SystemAware` and retain the generated
app manifest so WinForms and Godot use the same display scaling. The
[WinForms host](/hosts/winforms) targets `net10.0-windows` with
`UseWindowsForms` enabled.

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
