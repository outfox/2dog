---
title: Agile Event Flushing
description: "Enable Godot's agile event flushing on desktop, mobile, and web with 2dog so input reaches every physics and idle step, not just on Android."
tagline: "Flush input before every physics and idle step on all platforms, not just Android."
keywords: "Godot agile event flushing, Godot input latency, Godot physics input"
---

# Agile Event Flushing

Official Godot's `input_devices/buffering/agile_event_flushing` setting flushes buffered input events before every physics step and before the idle (`_process`) step instead of once per rendered frame. When a frame runs multiple physics steps – for example, when the frame rate drops below the physics tick rate, or when physics ticks faster than the display – mid-frame input reaches the next step instead of waiting for the next frame.

In official Godot, this only works on Android, where input arrives asynchronously from the UI thread. On desktop, iOS, and web, official Godot pumps platform events and joypads only once per frame before `Main::iteration()`, so mid-frame flushes have nothing new to deliver.

2dog's Godot fork extends agile event flushing to all platforms (on the 4.8 line). Before each additional physics step and before `_process` (whenever at least one physics step ran), 2dog pumps `DisplayServer::process_events()`, polls OS-owned SDL joypads, and flushes `Input`'s event buffer. On Wayland, the per-frame main-loop callback still runs once per frame.

## Enable it

Turn on agile event flushing in `project.godot` (or in the Godot Editor under **Project Settings > Input Devices > Buffering > Agile Event Flushing**, with **Advanced Settings** enabled):

```ini
[input_devices]

buffering/agile_event_flushing=true
```

The setting is `false` by default. Because it uses Godot's existing project setting, enabling it stays compatible with official Godot (which applies it on Android and leaves other platforms at once-per-frame delivery).

## Platform support

| Platform | Mid-frame input flushed | Notes |
| --- | --- | --- |
| Windows, Linux (X11 / Wayland), macOS | Keyboard, mouse, pointer/pen, SDL joypads | Pumps OS events and SDL joypads between steps; Wayland keeps its main-loop callback once per frame |
| Android | Key, touch, joystick | Same behavior as official Godot; events arrive from the UI thread and flush before each step |
| iOS | SDL gamepads | Touch events are delivered by iOS only between frames |
| Web (HTML5 / Blazor) | Gamepads | Browser DOM keyboard, mouse, and touch events fire only between frames |

## Keep in mind

- **When it helps most:** frames that execute multiple physics steps (for instance, frame rate drops or high `physics/common/physics_ticks_per_second`). Even at one physics step per frame, events arriving during physics reach `_process` in the same frame instead of waiting for the next one.
- **Accumulated input:** agile event flushing works alongside `Input.UseAccumulatedInput` (enabled by default). Motion events still accumulate between flushes; disable `UseAccumulatedInput` if you need every raw motion event delivered individually on each flush.
- **Project compatibility:** projects with `buffering/agile_event_flushing=true` still open and run normally in official Godot, with mid-frame flushing active only on Android there.
