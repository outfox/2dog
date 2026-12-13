---
title: New Tricks
description: "New Tricks are 2dog features that go beyond official Godot, including Forward+ and Mobile on the web, a WebGPU driver, custom URI schemes, and all-platform agile event flushing."
tagline: "Meet the tricks 2dog adds on top of official Godot, and learn what they cost."
keywords: "Godot WebGPU, Godot Forward+ web, Godot fork features, Godot URI schemes, Godot agile event flushing"
---

# New Tricks

Want a little extra? New Tricks are features that 2dog adds on top of official Godot.
They span [2dog's Godot fork](https://github.com/outfox/godot) (along with most of 2dog's own tweaks and fixes) and 2dog's host APIs, and are unlikely to land in upstream Godot.

![A white anthro dog in a hacker hoodie pouring syrup on a stack of pancakes, next to their blue robot dog balancing its own stack](../../img/2dog-pancakes.png)
*(the regular serving is already pretty good, though)*

## Available tricks

- [Agile Event Flushing](/configuration/new-tricks/agile-event-flushing) – flush platform input and joypads before every physics and idle step on every platform, not just Android.
- [C# Docs in the Inspector](/configuration/new-tricks/inspector-docs) – show XML doc comments and `[Description]` attributes of C# exports as inspector tooltips and help pages in 2dog editor hosts.
- [Forward+ & Mobile (Web)](/configuration/new-tricks/web-renderers) – run Godot's Forward+ and Mobile renderers in the browser and bake shaders ahead of time.
- [Hidden Window](/configuration/new-tricks/hidden-window) – render on the GPU without showing Godot's window.
- [No Taskbar](/configuration/new-tricks/no-taskbar) – keep a window visible without a taskbar button or Dock icon.
- [WebGPU](/configuration/new-tricks/webgpu) – opt-in WebGPU driver for Forward+ and Mobile on desktop and web, with fallback and adapter limit details.
- [URI Schemes](/configuration/new-tricks/uri-schemas) – register custom desktop URI schemes and handle deep links in your host.

## A word of caution...

::: warning
New Tricks may deviate from official Godot. Some are experimental and may break compatibility on certain platforms.
:::

- A trick may support only specific platforms or [build variants](/build-variants).
- A project that depends on a trick may not run on official Godot builds.
- Behavior may change between 2dog releases while a trick matures.
