---
title: Qt Quick
description: "Embed Godot in a Qt Quick (QML) app built with Qt Bridge for C#, with QML items over the game."
tagline: "Learn how to embed Godot in a Qt Quick app, with QML right on top."
keywords: "embed Godot in Qt, Qt Quick, QML"
---

# Qt Quick

The Qt Quick host uses `2dog.qt` and [Qt Bridge for C#](https://github.com/qt/qtbridge-csharp) to embed Godot in a QML scene, with QML items (including translucent ones) rendered on top.

![Illus. Diego Rago: a white anthro dog in a hacker hoodie and glasses walking their blue Godot robot dog](../img/2dog-harmony.png)
*(QML on top, Godot underneath, C# all the way down)*

::: warning Experimental
Qt Bridge for C# is pre-release software. Tested on Windows x64; Linux and macOS builds are untested.
:::

## Use It

```bash
dnx 2dog add --qt
dotnet run --project MyGame.qt
```

Windows x64 bundles Qt. On Linux and macOS, [install Qt 6](https://doc.qt.io/qt-6/get-and-install-qt.html) and pass `-p:QtDir=/path/to/qt6`.

## Customize It

Create `QtGodotSession` in `Main` before loading QML, and place `GodotView` from the `TwoDog` module in your QML window:

```csharp
using Qt.Quick;
using twodog;

using var session = new QtGodotSession("MyGame", args: args);
Qml.LoadFromRootModule("Main");
Qml.WaitForExit();
```

```qml
import QtQuick
import TwoDog

Window {
    width: 1280; height: 720; visible: true
    GodotView { anchors.fill: parent; focus: true }
}
```

### Rendering and lifecycle

Qt's GUI thread pumps the engine once per Qt Quick frame. Session events (`Started`, `FrameAdvanced`, `ActiveModeChanged`, `Stopped`) and QML-invoked C# methods run on the GUI thread and can use `session.Engine.Tree` directly (see [C# and QML](https://github.com/qt/qtbridge-csharp/blob/dev/docs/csharp-and-qml.md)). Windows D3D11 shares a GPU texture; other backends fall back to CPU readback.

## Publish It

Qt Bridge deploys Qt next to the app during build. `dotnet publish` is untested, and Native AOT is unsupported.

## Licensing

::: info Licensing
`2dog.qt` is MIT-licensed and ships no Qt code. Qt and Qt Bridge are under [LGPL-3.0 or a commercial license](https://www.qt.io/licensing/) – shipping them requires notices, source availability, and replaceable/rebuildable LGPL components. This is not legal advice.
:::

## Requirements

- Windows x64, Linux x64, or macOS arm64; [CMake](https://cmake.org/download/), [Ninja](https://ninja-build.org/), and a C++ toolchain; Qt 6 on Linux/macOS.

## Limitations

- One `GodotView` at a time; minimizing keeps the engine ticking unless `IsPaused` is set.
- US physical keycodes only; no IME; captured mouse hides the cursor without confining it.

See [Qt Quick Configuration](/configuration/qt).
