---
title: Generic .NET Configuration
description: "MSBuild settings for the generic .NET host: shared engine properties, publish profiles, MSIX packaging, and Native AOT."
tagline: "Learn how to configure your generic .NET host, from pack export to Native AOT."
---

# Generic .NET Configuration

The [generic host](/hosts/generic) includes the .NET runtime in published
builds by default. This command targets Windows x64.

```bash
dotnet publish MyGame.2dog -c Release -r win-x64
```

## Keep the Windows console open

The generated host hides the Windows console in Release builds. Set
`OutputType` to `Exe` in `MyGame.2dog.csproj` to keep it visible.

## Choose a distribution format

For a repeatable build, use a [publish profile](/configuration#publish-profiles).
To distribute a Windows installer, see [MSIX packages](/configuration#msix-packages).

To compile [ahead of time](/configuration#native-aot) on Windows, add `PublishAot`.

```bash
dotnet publish MyGame.2dog -c Release -r win-x64 -p:PublishAot=true
```

See [desktop publishing](/configuration#desktop-publishing) for other
packaging options. [Global settings](/configuration#properties) control
the game directory, resource import, analyzers and engine variant.
