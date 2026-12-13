---
title: Qt Quick
description: "Embed Godot in a Qt Quick (QML) app built with Qt Bridge for C#, with QML items over the game."
tagline: "Learn how to embed Godot in a Qt Quick app, with QML right on top."
keywords: "embed Godot in Qt, Qt Quick, QML"
---

# Qt Quick

The Qt Quick host uses `2dog.qt` and [Qt Bridge for C#](https://github.com/qt/qtbridge-csharp) to embed Godot in a QML scene, with QML items (including translucent ones) rendered on top.

![Illustration by Diego Rago of Lucky sitting with an arm around Dogbot](../img/2dog-harmony.png)
*"How about we stay embed today?"*

::: warning Experimental
Qt Bridge for C# is pre-release software. Tested on Windows x64; Linux and macOS builds are untested.
:::

## Requirements

Install [CMake](https://cmake.org/download/), [Ninja](https://ninja-build.org/)
and a C++ toolchain. Windows x64 includes Qt in the Bridge package. On
Linux x64 and macOS ARM64, [install Qt 6](https://doc.qt.io/qt-6/get-and-install-qt.html)
and pass `-p:QtDir=/path/to/qt6` when building.

## Run the QML window {#use-it}

Run these commands from your game directory.

```bash
dnx 2dog add --qt
dotnet run --project MyGame.qt
```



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

Qt advances Godot once per Qt Quick frame on the GUI thread. You can
access `session.Engine.Tree` directly in
[C# methods called from QML](https://github.com/qt/qtbridge-csharp/blob/dev/docs/csharp-and-qml.md)
and in the session's event handlers.

Use `Started` and `Stopped` for session setup and cleanup. `FrameAdvanced`
fires each frame and `ActiveModeChanged` reports changes in presentation.
Windows with D3D11 shares a GPU texture. Other backends copy frames
through the CPU.

## Publish It

Qt Bridge deploys Qt next to the app during build. `dotnet publish` is untested, and Native AOT is unsupported.

## Licensing

::: info Licensing
`2dog.qt` is MIT-licensed and ships no Qt code. Qt and Qt Bridge are under [LGPL-3.0 or a commercial license](https://www.qt.io/licensing/) – shipping them requires notices, source availability, and replaceable/rebuildable LGPL components. This is not legal advice.
:::

## Limitations

Use one `GodotView` at a time. Set `IsPaused` if the engine should stop
advancing while the window is minimized.

The host uses US physical keycodes and doesn't support IME composition.
Captured mouse mode hides the pointer but doesn't confine it.

See [Qt Quick Configuration](/configuration/qt).
