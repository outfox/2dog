---
title: New Tricks
description: "Explore 2dog features such as the experimental GDScript JIT, Forward+ rendering on the web and custom URI schemes."
tagline: "Meet the tricks 2dog adds on top of official Godot, and learn what they cost."
keywords: "Godot WebGPU, Godot Forward+ web, Godot fork features, Godot URI schemes, Godot agile event flushing"
---

# New Tricks

2dog adds a few tricks to Godot, from C# tooltips in the Inspector to
Forward+ rendering in the browser.

## Available tricks

| Task | Guide |
| --- | --- |
| Show C# export comments as tooltips | [C# Docs in the Inspector](./inspector-docs) |
| Read new input between physics ticks | [Agile Event Flushing](./agile-event-flushing) |
| Compile GDScript at build time and call it from C# | [GDScript to .NET IL](/cli/configure#choose-how-to-run-gdscript) |
| Compile GDScript to native code at runtime | [GDScript JIT](./gdscript-jit) |
| Open a level from a link | [URI Schemes](./uri-schemas) |
| Render off-screen with the GPU | [Hidden Window](./hidden-window) |
| Show a window without a taskbar button or Dock icon | [No Taskbar](./no-taskbar) |
| Use Forward+ or Mobile in a browser | [Web Renderers](./web-renderers) |
| Try a different graphics driver on desktop or web | [WebGPU](./webgpu) |

![A white anthro dog in a hacker hoodie pouring syrup on a stack of pancakes, next to their blue robot dog balancing its own stack](../../img/2dog-pancakes.png)
*(The regular serving is already pretty good, though.)*

## Shipping with official Godot {#a-word-of-caution}

If you also export from the official Godot editor, test that build separately.
For example, the same C# scripts work there, but the Inspector won't show
their tooltips.

Some features need a particular platform or [build variant](/build-variants)
of [2dog's Godot fork](https://github.com/outfox/godot). Experimental features
can change between releases.
