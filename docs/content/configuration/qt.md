---
title: Qt Quick Configuration
description: "MSBuild and session settings for Qt Quick hosts: Qt location, the TwoDog QML module, and presentation."
tagline: "Learn how to configure Godot in your Qt Quick app, from Qt to GPU sharing."
---

# Qt Quick Configuration

Set properties in `MyGame.qt.csproj`, which references `2dog.qt`, `2dog.engine` (or `2dog.engine.double`), and the platform's [Qt Bridge for C#](https://github.com/qt/qtbridge-csharp) package (`QtGroup.Qt.Bridge.CSharp.<rid>`).
[Global settings](/configuration#properties) control the game directory, resource import, analyzers, and native variant.

## Qt location

`QtDir` points to the Qt 6 prefix containing `lib/cmake/Qt6/Qt6Config.cmake`. The `win-x64` Qt Bridge package sets it to its bundled Qt; on Linux and macOS, pass it on every build:

```bash
dotnet build MyGame.qt -p:QtDir=/path/to/qt6
```

See the [Qt Bridge documentation](https://github.com/qt/qtbridge-csharp) for Qt Bridge MSBuild settings such as export mode and resource packaging.

## The TwoDog QML module

`2dog.qt` ships the `TwoDog` QML module (`GodotView`) as C++ source and builds it with CMake and Ninja against `QtDir` in `obj/`, then copies it to `TwoDog/` beside the output. It rebuilds when its sources or `QtDir` change. On Windows, MSBuild uses the newest Visual Studio C++ toolchain; keep the NuGet packages folder short (the default `%USERPROFILE%\.nuget\packages` is fine) so Qt's CMake paths stay under Windows' 260-character limit.

## Session properties

Configure `QtGodotSession` at startup:

| Property | Default | Purpose |
| --- | --- | --- |
| `PresentationMode` | `Auto` | Prefer GPU texture sharing (Direct3D 11 on Windows) with CPU fallback; `Gpu` requires sharing, `Cpu` forces readback |
| `ActiveMode` | `null` | Read-only: `Gpu` or `Cpu` while frames are presented |
| `IsPaused` | `false` | Gameplay pause; set before startup or on the GUI thread |

```csharp
using var session = new QtGodotSession("MyGame", args: args)
{
    PresentationMode = QtPresentationMode.Cpu,
};
```

## Publishing

`dotnet publish` is untested for Qt Quick, and Native AOT is unsupported.

See the [Qt Quick host guide](/hosts/qt) for setup, rendering behavior, threading, and licensing.
