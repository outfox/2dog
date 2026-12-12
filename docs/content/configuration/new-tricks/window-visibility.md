---
title: Hidden Window & No Taskbar
description: "Keep a desktop Godot window off-screen with --hidden-window or visible without an OS taskbar or Dock icon using --no-taskbar."
tagline: "Run Godot off-screen or keep visible test windows off your taskbar."
keywords: "Godot hidden window, Godot no taskbar, Godot hide Dock icon, 2dog window visibility"
---

# Hidden Window & No Taskbar

2dog's Godot fork adds two desktop display switches for controlling whether the
engine's window appears on screen or in the OS taskbar, Dock, and window
switcher while GPU rendering stays active:

| Switch | Main window | Taskbar / Dock / switcher | Typical use |
| --- | --- | --- | --- |
| `--hidden-window` | Never shown (renders off-screen) | Omitted on Windows/X11; on macOS, also pass `--no-taskbar` | Embedding hosts (`2dog.avalonia`, `2dog.qt`), off-screen GPU rendering, silent background renders |
| `--no-taskbar` | Shown normally | Omitted | Rendering test runs (`twodog.Testing.Fixture`), overlay tools, companion windows |

Both switches keep the full Vulkan, D3D12, WebGPU, or OpenGL rendering pipeline
active (unlike `--headless`, which uses the dummy display and rendering
drivers).

## Usage

Pass either switch in `args` when creating `twodog.Engine` (or on your host's
command line):

```csharp
// Keep Godot off-screen while rendering to its viewport texture
using var hidden = new twodog.Engine("MyGame", args: ["--hidden-window"]);

// Show the window normally, but omit it from the taskbar, Dock, and Alt-Tab
using var quiet = new twodog.Engine("MyGame", args: ["--no-taskbar"]);
```

Rendering test fixtures (`twodog.Testing.Fixture`, `RenderingCollection`, and
`GodotRenderingTestFixture`) pass `--no-taskbar` automatically so test runs do
not clutter the taskbar or Dock. Subclass `twodog.Testing.FixtureBase` directly
if a test needs custom startup flags such as `--hidden-window` or a standard
taskbar button.

`2dog.avalonia` (`GodotSession`) and `2dog.qt` (`QtGodotSession`) pass
`--hidden-window` automatically so the UI framework's own window is the only
visible window.

## Platform behavior

### `--hidden-window`

| Platform | Behavior |
| --- | --- |
| Windows | Skips `ShowWindow` on startup and mode/flag changes, and leaves OS mouse capture to the host. |
| Linux (X11) | Keeps the window unmapped and ignores foreground requests that would map it. |
| Linux (Wayland) | Wayland requires mapping the main window on creation, so `--hidden-window` logs a warning and falls back to X11. |
| macOS | Keeps the `NSWindow` unmapped, suppresses focus and OS pointer warping, and preserves logical window mode state. |

### `--no-taskbar`

| Platform | Behavior |
| --- | --- |
| Windows | Omits `WS_EX_APPWINDOW` and attaches unowned windows to a hidden helper owner HWND at creation time (zero taskbar flicker, normal window chrome preserved). |
| Linux (X11) | Sets `_NET_WM_STATE_SKIP_TASKBAR` and `_NET_WM_STATE_SKIP_PAGER` before mapping each window. |
| Linux (Wayland) | No effect; Wayland's `xdg-shell` protocol does not expose a client-side skip-taskbar hint. |
| macOS | Sets `NSApplicationActivationPolicyAccessory` when Godot owns `NSApplication`, omitting the Dock icon and Cmd-Tab entry while keeping windows visible. |

## Keep in mind

- **Minimizing a `--no-taskbar` window on Windows:** because there is no taskbar
  button, minimizing a window with `--no-taskbar` shrinks it to a small title
  bar above the bottom-left corner of the desktop, matching standard Windows
  `ShowInTaskbar = false` behavior.
- **Combining switches:** `--hidden-window` already prevents taskbar entries on
  Windows and X11 because the window is never shown. Pair it with `--no-taskbar`
  on macOS if you also want an unhosted off-screen process omitted from the
  Dock.
- **Official Godot compatibility:** `--hidden-window` and `--no-taskbar` are
  2dog fork switches; official Godot binaries reject unknown flags or ignore
  them depending on version.
