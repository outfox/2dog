---
title: Forward+ and Mobile Renderers on the Web
description: "Run Forward+ or Mobile in the browser with WebGPU and bake shaders before publishing."
tagline: "Swap Compatibility for Forward+ or Mobile on the web and cut shader compilation time."
keywords: "Godot Forward+ web, Godot Mobile renderer web, Godot shader baking, Godot C# web export"
---

# Forward+ and Mobile Renderers on the Web

If your game uses Forward+ or Mobile on desktop, you can try the same
renderer in a browser with 2dog's experimental [WebGPU driver](./webgpu).
Official Godot and new 2dog web projects use Compatibility with WebGL 2.

Test your game in Compatibility too. If the browser can't start WebGPU,
the host [falls back to WebGL](./webgpu#web-host) using the same game pack.

## Replace Compatibility on the web

Set the web override in `project.godot`. This leaves your desktop renderer
alone. The editor's renderer picker doesn't show the web override.

```ini
[rendering]

renderer/rendering_method.web="forward_plus"
```

For Mobile, use `"mobile"` instead. To go back to Compatibility, set
`"gl_compatibility"`. Changing the renderer in the editor won't clear
an explicit web override.

## Bake shaders before exporting

Without shader baking, the first load of a Forward+ game can take
5 to 10 minutes. The browser may report that the page is unresponsive
while it translates the shaders.

In `export_presets.cfg`, find your web preset and enable baking in its
options. Replace `3` with the preset number. Repeat for each web preset.

```ini
[preset.3.options]

shader_baker/enabled=true
```

Publish the [Web host](/hosts/web) again.

```bash
dotnet publish MyGame.web
```

Look in the publish log for the size of the baked shaders per renderer.
If you don't see a size, check that you edited the preset named by
[`TwoDogWebExportPreset`](/configuration/web#properties) (`Web` by default).

The pack contains the translated shaders. The GPU still compiles pipelines
at runtime.

A build machine can run this export without a display. It needs a hardware
or software graphics adapter for Vulkan or, on macOS, Metal. For example,
a Linux build machine can use lavapipe.

## Choosing between Forward+ and Mobile

On devices that can't run Forward+, 2dog tries Mobile. The web SDK bakes
shaders for both by default so either renderer can use the same pack.
Check the [device limits](./webgpu#adapter-and-shader-limits) if the game
starts with different lighting or effects.

To reduce the pack size, add the following to a `PropertyGroup` in the
web host project. Devices that switch to Mobile will have to translate
those shaders at runtime.

```xml
<TwoDogBakeShaders>forward_plus</TwoDogBakeShaders>
```

Set the value to `none` to skip baking. Compatibility compiles its shaders
at runtime.

::: details Bake shaders for desktop, Android or iOS
Set `TwoDogBakeShaders` in the host project and enable baking in the export
preset. The preset's target driver determines the cache format. Bake Metal
on macOS and Direct3D 12 on Windows. If the build machine lacks the target
driver's shader baker, the game compiles shaders at runtime.
:::
