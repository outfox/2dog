---
title: No Taskbar
description: "Use --no-taskbar to keep Godot windows visible without a taskbar button or Dock icon."
tagline: "Keep test windows and overlays off your taskbar or Dock."
keywords: "Godot no taskbar, Godot hide Dock icon, Godot overlay windows"
---

# No Taskbar

Use `--no-taskbar` to keep an overlay or companion window visible without
giving it a taskbar button or Dock icon. On Wayland the flag has no effect.

To hide the window itself while keeping GPU rendering active, use
[Hidden Window](./hidden-window).

## Try it with a desktop host {#usage}

From the game directory, start the [generic host](/hosts/generic).

```bash
dotnet run --project MyGame.2dog -- --no-taskbar
```

You should see your game window. On Windows, check that it has its
usual borders but no taskbar button. If you minimize it, look for a
small title bar near the bottom left of the desktop.

In your own host, pass the flag when you create the engine.

```csharp
using var engine = new twodog.Engine("MyGame", args: ["--no-taskbar"]);
```

### Rendering tests

The [rendering fixtures](/api/fixture-base#fixture) already hide the button.
This includes `twodog.Testing.Fixture`, xUnit's `RenderingCollection` and
NUnit's `GodotRenderingTestFixture`. If your test needs a standard taskbar
button, derive from [`FixtureBase`](/api/fixture-base#fixturebase) and omit
the flag.

## Platform behavior

| Platform | What changes |
| --- | --- |
| Windows | The window opens without flashing a taskbar button. |
| Linux (X11) | Godot asks the window manager to omit the window from the taskbar and workspace pager. |
| Linux (Wayland) | The window still appears in the taskbar. |
| macOS | When Godot owns the application, it hides the Dock icon and the Cmd-Tab entry. |

::: details Window manager settings
On Windows, Godot omits `WS_EX_APPWINDOW` and gives unowned windows a
hidden owner. Minimizing works like `ShowInTaskbar = false`.

On X11, Godot sets `_NET_WM_STATE_SKIP_TASKBAR` and
`_NET_WM_STATE_SKIP_PAGER` before mapping each window. Wayland's
`xdg-shell` has no equivalent hint. On macOS, Godot sets
`NSApplicationActivationPolicyAccessory` when it owns `NSApplication`.
:::

`--no-taskbar` is specific to 2dog's Godot fork. Official Godot builds
may ignore or reject it.
