---
title: Avalonia Configuration
description: "MSBuild settings for Avalonia hosts: shared engine settings, desktop pack export, and Native AOT."
tagline: "Learn how to configure Godot in your Avalonia app, up to Native AOT."
---

# Avalonia Configuration

If the game and your controls scale differently, check that
`MyGame.avalonia.csproj` still uses the generated app manifest. For GPU
presentation or Linux EGL problems, set
[`TWODOG_AVALONIA_DIAG=1`](/configuration/environment-variables#debugging-and-diagnostics).

## Publish with Native AOT

The [Avalonia host](/hosts/avalonia) references `2dog.avalonia` and
selects either `2dog.engine` or `2dog.engine.double`. To publish for
Windows x64 with Native AOT, build on Windows.

```bash
dotnet publish MyGame.avalonia -c Release -r win-x64 -p:PublishAot=true
```

See [desktop publishing](/configuration#desktop-publishing) for other
packaging options. [Global settings](/configuration#properties) control
the game directory, resource import, analyzers and engine variant.
