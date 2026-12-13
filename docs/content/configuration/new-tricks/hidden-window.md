---
title: Hidden Window
description: "Use --hidden-window to render Godot frames on the GPU without showing a desktop window."
tagline: "Render off-screen while your host application shows the game."
keywords: "Godot hidden window, Godot off-screen rendering, 2dog embedding"
---

# Hidden Window

To show a Godot viewport inside your own app, keep the GPU running and
hide Godot's window with `--hidden-window`. The [Avalonia](/hosts/avalonia)
and [Qt](/hosts/qt) hosts already do this in `GodotSession` and
`QtGodotSession`.

If you only need game logic, use `--headless`. It replaces the display
and rendering drivers with dummy drivers, so you won't get rendered frames.

## Render without showing a window {#usage}

To try it with the generic host, run the game for 300 iterations and quit.
The process runs without opening a game window.

```bash
dotnet run --project MyGame.2dog -- --hidden-window --quit-after 300
```

In your own host, pass the flag when you create the engine.

```csharp
using var engine = new twodog.Engine("MyGame", args: ["--hidden-window"]);
```

For an off-screen rendering test, derive from
[`twodog.Testing.FixtureBase`](/api/fixture-base#fixturebase) and pass
`--hidden-window` to its constructor.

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
