---
title: Hidden Window
description: "Use --hidden-window to render Godot frames on the GPU without showing a desktop window."
tagline: "Render off-screen while your host application shows the game."
keywords: "Godot hidden window, Godot off-screen rendering, 2dog embedding"
---

# Hidden Window

Use `--hidden-window` when you need rendered frames but want to keep Godot's
own window hidden. For example, a desktop app can display the game's viewport
texture inside its own window.

Godot keeps its GPU rendering pipeline active. If you only need to run game
logic, `--headless` uses dummy display and rendering drivers instead.

## Usage

Pass `--hidden-window` on your host's command line or in the arguments to
`twodog.Engine`.

```csharp
using var engine = new twodog.Engine("MyGame", args: ["--hidden-window"]);
```

The [Avalonia](/hosts/avalonia) and [Qt](/hosts/qt) hosts already pass this
flag in `GodotSession` and `QtGodotSession`. For off-screen rendering tests,
derive from [`twodog.Testing.FixtureBase`](/api/fixture-base#fixturebase)
and pass `--hidden-window` to its constructor.

## Platform behavior

| Platform | Behavior |
| --- | --- |
| Windows | Godot skips `ShowWindow` at startup and when window modes or flags change. The host controls mouse capture. |
| Linux (X11) | Godot keeps the window unmapped and ignores foreground requests that would show it. |
| Linux (Wayland) | Wayland requires the main window to be mapped at creation. Godot logs a warning and falls back to X11. |
| macOS | Godot keeps the `NSWindow` unmapped, suppresses focus and pointer warping, and preserves the logical window mode. |

On Windows and X11, the hidden window has no taskbar entry. On macOS, add
[`--no-taskbar`](/configuration/new-tricks/no-taskbar) to hide the Dock icon
when Godot owns the application. You can also use that flag alone to keep
the window visible without a taskbar entry.

`--hidden-window` is specific to 2dog's Godot fork. Official Godot builds
may ignore or reject it.
