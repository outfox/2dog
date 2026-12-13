---
title: Qt Quick
description: "Embed Godot in a Qt Quick (QML) app built with Qt Bridge for C#, with QML items over the game."
tagline: "Learn how to embed Godot in a Qt Quick app, with QML right on top."
keywords: "embed Godot in Qt, Qt Quick, QML"
---

# Qt Quick

Put a Godot viewport in your QML window with `2dog.qt` and
[Qt Bridge for C#](https://github.com/qt/qtbridge-csharp). You can draw
Qt Quick controls over the game, including translucent panels.

![Illustration by Diego Rago of Lucky sitting with an arm around Dogbot](../img/2dog-harmony.png)
*"How about we stay embed today?"*

::: warning Experimental
Qt Bridge for C# is prerelease software. The host has been tested on
Windows x64. Linux and macOS builds are untested.
:::

## Requirements

Install [CMake](https://cmake.org/download/), [Ninja](https://ninja-build.org/)
and a C++ toolchain. Windows x64 includes Qt in the Bridge package. On
Linux x64 and macOS ARM64, [install Qt 6](https://doc.qt.io/qt-6/get-and-install-qt.html)
before building.

## Run the QML window {#use-it}

Run these commands from your game directory. On Linux and macOS, append
`-p:QtDir=/path/to/qt6` to the second command. Use the
[Qt installation root](/configuration/qt#qt-location) on your machine.

```bash
dnx 2dog add --qt
dotnet run --project MyGame.qt
```

In the generated window, look for the controls over the top right
corner of the game.

## Add Godot to a QML window {#customize-it}

In `Program.cs`, create a `QtGodotSession` before loading the QML.

```csharp
using Qt.Quick;
using twodog;

using var session = new QtGodotSession("MyGame", args: args);
Qml.LoadFromRootModule("Main");
Qml.WaitForExit();
```

In `Main.qml`, import `TwoDog` and add a `GodotView` to the window.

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
On Windows, Direct3D 11 lets Qt and Godot share a GPU texture.
Other backends copy frames through the CPU.

## Distribute the app {#publish-it}

Qt Bridge copies Qt next to the app during the build. `dotnet publish`
is untested. The host doesn't support Native AOT.

## Licensing

`2dog.qt` uses the MIT license and includes no Qt code. Qt and Qt Bridge
use [LGPL-3.0 or a commercial license](https://www.qt.io/licensing/).
If you ship them under the LGPL, check the requirements for notices,
source availability and replacing or rebuilding the LGPL components.
This is not legal advice.

## Limitations

Use one `GodotView` at a time. Set `IsPaused` if the engine should stop
advancing while the window is minimized.

The host uses US physical keycodes and doesn't support IME composition.
Captured mouse mode hides the pointer but doesn't confine it.

See [Qt Quick Configuration](/configuration/qt).
