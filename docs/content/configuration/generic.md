---
title: Generic .NET Configuration
description: "MSBuild settings for the generic .NET host: shared engine properties, publish profiles, MSIX packaging, and Native AOT."
tagline: "Learn how to configure your generic .NET host, from pack export to Native AOT."
---

# Generic .NET Configuration

Set properties in `MyGame.2dog.csproj`, which references `2dog.engine`.
[Global settings](/configuration#properties) control the game directory, resource import, analyzers, and native variant.
[Desktop publishing](/configuration#desktop-publishing) covers pack export, `OutputType` (set `OutputType=Exe` to keep the Windows console in Release), self-contained, single-file, Native AOT, ReadyToRun, [publish profiles](/configuration#publish-profiles), and [MSIX packages](/configuration#msix-packages).

```bash
dotnet publish MyGame.2dog -c Release -r win-x64 -p:PublishAot=true
```

See the [generic host guide](/hosts/generic) for running the host and passing Godot arguments.
