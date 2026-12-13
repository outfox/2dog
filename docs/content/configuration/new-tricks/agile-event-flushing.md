---
title: Agile Event Flushing
description: "Enable Godot's agile event flushing on desktop, mobile, and web with 2dog so input reaches every physics and idle step, not just on Android."
tagline: "Flush input before every physics and idle step on all platforms, not just Android."
keywords: "Godot agile event flushing, Godot input latency, Godot physics input"
---

# Agile Event Flushing

A player presses jump between two physics ticks. With agile event
flushing, the game can respond on the next tick, even if Godot hasn't
drawn another frame yet.

This matters when several ticks run in one frame. At 30 frames per
second with physics set to 60 ticks per second, you usually get two
chances per frame to pick up a button press.

Godot already offers this setting on Android. 2dog extends it to desktop,
iOS and the web. Which inputs can arrive between ticks depends on the
[platform](#platform-support).

## Enable it

Agile event flushing is off by default.

1. In **Project Settings**, turn on **Advanced Settings**.
2. Under **Input Devices**, open **Buffering**.
3. Enable **Agile Event Flushing**.

You can also set it in `project.godot`.

```ini
[input_devices]

buffering/agile_event_flushing=true
```

Keep the setting if you also ship with official Godot. There it takes
effect on Android alone.

## Platform support

| Platform | Input available between ticks |
| --- | --- |
| Windows, Linux and macOS | Keyboard, mouse, pen and SDL gamepads |
| Android | Keys, touch and joysticks |
| iOS | SDL gamepads |
| Web and Blazor | Gamepads |

On iOS, touch events arrive between frames. Browsers also wait until
between frames to deliver keyboard, mouse and touch events. Changing the
setting can't make those events arrive sooner.

## When your script receives input {#keep-in-mind}

After the first physics tick, 2dog checks for new input before each
additional tick and again before `_process`. Even with one tick per frame,
`_process` can see input that arrived during physics.

If you're drawing with a mouse or pen and need individual motion events,
set `Input.UseAccumulatedInput` to `false`. By default, Godot still combines
similar motion events between checks.

::: details How 2dog checks for events
On desktop, 2dog calls `DisplayServer::process_events()`, polls SDL gamepads
and flushes the input buffer. On Wayland, the main loop callback still runs
once per frame. On Android, the UI thread delivers events asynchronously.
:::
