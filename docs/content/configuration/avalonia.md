---
title: Avalonia Configuration
description: "Configure the display and publish a Godot game inside an Avalonia app."
tagline: "Check display scaling or try Native AOT on Windows."
---

# Avalonia Configuration

If the game and your controls scale differently, open
`MyGame.avalonia/MyGame.avalonia.csproj`. Check that `ApplicationManifest`
points to the generated `app.manifest`.

To diagnose a blank viewport, set
[`TWODOG_AVALONIA_DIAG=1`](/configuration/environment-variables#diagnose-avalonia-rendering)
and look for `2DOG_GPU:` in the terminal. On Windows, change `OutputType`
from `WinExe` to `Exe` to see the log.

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
