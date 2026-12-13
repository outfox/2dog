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

```bash
dotnet run --project MyGame.2dog -- --no-taskbar
```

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

| Platform | Behavior |
| --- | --- |
| Windows | Godot omits `WS_EX_APPWINDOW` and assigns a hidden owner to unowned windows at creation. This prevents a taskbar button from flashing while preserving normal window borders. |
| Linux (X11) | Godot sets `_NET_WM_STATE_SKIP_TASKBAR` and `_NET_WM_STATE_SKIP_PAGER` before mapping each window. |
| Linux (Wayland) | The flag has no effect because `xdg-shell` has no client-side hint for hiding taskbar entries. |
| macOS | When Godot owns `NSApplication`, it sets `NSApplicationActivationPolicyAccessory` to hide the Dock icon and Cmd-Tab entry. |

On Windows, minimizing a window without a taskbar button leaves a small
title bar near the bottom-left corner of the desktop. This matches the
standard Windows behavior for `ShowInTaskbar = false`.

`--no-taskbar` is specific to 2dog's Godot fork. Official Godot builds
may ignore or reject it.
