---
title: Qt Quick Configuration
description: "MSBuild and session settings for Qt Quick hosts: Qt location, the TwoDog QML module, and presentation."
tagline: "Learn how to configure Godot in your Qt Quick app, from Qt to GPU sharing."
---

# Qt Quick Configuration

If the build can't find Qt, check the directory that contains
`lib/cmake/Qt6/Qt6Config.cmake`. Use the Qt installation root as `QtDir`.

## Qt location

The Windows x64 [Qt Bridge package](https://github.com/qt/qtbridge-csharp)
sets `QtDir` to the bundled Qt installation. On Linux and macOS, supply
the path on each build.

```bash
dotnet build MyGame.qt -p:QtDir=/path/to/qt6
```

For export mode and resource packaging, see the
[Qt Bridge documentation](https://github.com/qt/qtbridge-csharp).

## The TwoDog QML module

The `TwoDog` module provides `GodotView` in QML. When you build
`MyGame.qt.csproj`, CMake and Ninja compile the module from the C++ source
in `2dog.qt`. Look for the result in `TwoDog/` beside the application.
Changes to the source or `QtDir` trigger a rebuild in `obj/`.

On Windows, MSBuild selects the newest Visual Studio C++ toolchain.
If CMake reports a path longer than 260 characters, use a short NuGet
cache path such as `%USERPROFILE%\.nuget\packages`.

The host references the engine package for your precision and the
platform's `QtGroup.Qt.Bridge.CSharp.<rid>` package. See
[global settings](/configuration#properties) for the game directory
and engine variant.

## Session properties

If the game appears blank, try copying frames through the CPU for one
run. Set `PresentationMode` when creating the session in `Program.cs`.

```csharp
using var session = new QtGodotSession("MyGame", args: args)
{
    PresentationMode = QtPresentationMode.Cpu,
};
```

After startup, check `session.ActiveMode` to see which mode Qt is using.

| Property | Default | Purpose |
| --- | --- | --- |
| `PresentationMode` | `Auto` | Prefer GPU texture sharing (Direct3D 11 on Windows) with CPU fallback; `Gpu` requires sharing, `Cpu` forces readback |
| `ActiveMode` | `null` | Read-only: `Gpu` or `Cpu` while frames are presented |
| `IsPaused` | `false` | Gameplay pause; set before startup or on the GUI thread |

## Publishing

`dotnet publish` is untested for Qt Quick, and Native AOT is unsupported.

See the [Qt Quick host guide](/hosts/qt) for setup, rendering behavior, threading, and licensing.
