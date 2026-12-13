---
title: No Taskbar
description: "Use --no-taskbar to keep Godot windows visible without a taskbar button or Dock icon."
tagline: "Keep test windows and overlays off your taskbar or Dock."
keywords: "Godot no taskbar, Godot hide Dock icon, Godot overlay windows"
---

# No Taskbar

Use `--no-taskbar` for a visible overlay, companion window, or rendering
test that doesn't need its own taskbar button or Dock icon. The window
keeps rendering normally.

To render off-screen, use [Hidden Window](/configuration/new-tricks/hidden-window).

## Usage

Pass `--no-taskbar` on your host's command line or in the arguments to
`twodog.Engine`.

```csharp
using var engine = new twodog.Engine("MyGame", args: ["--no-taskbar"]);
```

The [rendering fixtures](/api/fixture-base#fixture) pass this flag automatically.
That includes `twodog.Testing.Fixture`, xUnit's `RenderingCollection`, and
NUnit's `GodotRenderingTestFixture`. If a test needs a standard taskbar button,
derive from [`twodog.Testing.FixtureBase`](/api/fixture-base#fixturebase)
and omit the flag.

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
