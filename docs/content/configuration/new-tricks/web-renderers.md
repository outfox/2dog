---
title: Forward+ and Mobile Renderers on the Web
description: "Use Godot's Forward+ or Mobile renderer instead of Compatibility on the web with 2dog, and bake shaders to reduce first-load compilation time."
tagline: "Swap Compatibility for Forward+ or Mobile on the web, and bake shaders for a faster load."
keywords: "Godot Forward+ web, Godot Mobile renderer web, Godot shader baking, Godot C# web export"
---

# Forward+ and Mobile Renderers on the Web

Official Godot supports only the Compatibility renderer on the web. 2dog adds Forward+ and Mobile in the browser through its experimental [WebGPU driver](/configuration/new-tricks/webgpu).

| Renderer | Web support | Graphics API |
| --- | --- | --- |
| Compatibility | Official Godot and 2dog (default) | WebGL |
| Mobile | 2dog only | WebGPU |
| Forward+ | 2dog only | WebGPU |

New templates default to Compatibility until you opt in. Browsers without WebGPU [fall back to Compatibility](/configuration/new-tricks/webgpu#web-host), so your content must also work there.

## Replace Compatibility on the web

Set the web renderer directly in `project.godot` under `[rendering]` (the Godot Editor's renderer picker does not expose this `.web` override, and the setting persists unless cleared in Project Settings):

```ini
[rendering]

renderer/rendering_method.web="forward_plus"
```

Use `"mobile"` for the Mobile renderer. During publish, Forward+ and Mobile select WebGPU when the native payload includes it; other settings select WebGL. See [WebGPU](/configuration/new-tricks/webgpu) for package support, host overrides, fallback behavior, and adapter limits.

## Bake shaders before exporting

**Enable shader baking in each web export preset.** Without baking, translating every Forward+ shader variant on the browser's main thread can take 5–10 minutes on first load and trigger an unresponsive-page prompt. Baking embeds translated shaders in the pack; GPU pipeline compilation still happens at runtime.

In `export_presets.cfg`, enable `shader_baker/enabled` in each web preset's options block (replace `3` with your preset index):

```ini
[preset.3.options]

shader_baker/enabled=true
```

Publishing runs a headless export with a windowless rendering device (Vulkan, or Metal on macOS), requiring a GPU or software adapter such as lavapipe, but no display.

By default, the web SDK bakes both `forward_plus` and `mobile` so adapters that fall back to Mobile can reuse the pack. Set `<TwoDogBakeShaders>forward_plus</TwoDogBakeShaders>` to shrink the pack, or `none` to skip baking. Compatibility compiles at runtime. Publish logs the deduplicated byte size per renderer.

`TwoDogBakeShaders` also opts desktop, Android, and iOS packs into shader baking when `shader_baker/enabled=true` is set in their export preset. The preset's target driver determines the cache format (bake Metal on macOS and Direct3D 12 on Windows; cross-publishing without the target baker falls back to runtime compilation).

## Choosing between Forward+ and Mobile

Forward+ support depends on adapter limits; adapters that cannot run it fall back to Mobile automatically. See [adapter and shader limits](/configuration/new-tricks/webgpu#adapter-and-shader-limits) for fallback thresholds and restrictions on SDFGI, VoxelGI, depth of field, and SSIL.
