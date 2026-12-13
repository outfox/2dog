---
title: WinUI 3 Configuration
description: "MSBuild settings for WinUI 3 hosts: desktop packs, self-contained Windows App SDK deployment, and Native AOT."
tagline: "Learn how to configure WinUI 3 hosts, from game packs to Native AOT."
---

# WinUI 3 Configuration

Build and publish the [WinUI 3 host](/hosts/winui) on Windows. The
generated app runs unpackaged on Windows x64 and includes the
[Windows App SDK runtime](https://learn.microsoft.com/windows/apps/package-and-deploy/self-contained-deploy/deploy-self-contained-apps).

## Publish with Native AOT

`MyGame.winui.csproj` references `2dog.engine` and `Microsoft.WindowsAppSDK`.
If you choose [single-file publishing](/configuration#limits), Windows
App SDK extracts all files on first launch. This command enables Native AOT.

```bash
dotnet publish MyGame.winui -c Release -p:PublishAot=true
```

See [desktop publishing](/configuration#desktop-publishing) for other
packaging options. [Global settings](/configuration#properties) control
the game directory, resource import, analyzers and engine variant.
