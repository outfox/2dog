---
title: Blazor Configuration
description: "Configure the Blazor WebAssembly client and publish it with the server."
tagline: "Choose which project gets your game settings."
---

# Blazor Configuration

Change the game settings in `MyGame.blazor/Client/MyGame.blazor.Client.csproj`.
Publish the server project to deploy both projects together.

The client sits two folders below your game, so `GodotProjectDir` usually
points to `../..`. See [global settings](/configuration#properties) for
other layouts.

## Client properties

The client uses [Web settings](/configuration/web#properties) for the
engine variant, export preset, shader baking, native symbols and memory.
The following settings affect how Blazor serves the game.

| Property | Behavior in Blazor |
| --- | --- |
| `TwoDogExportPack` | Exports the pack as a static web asset (`false` uses `wwwroot/godot.pck` in the client) |
| `TwoDogWebPackName` | Default `godot.pck`; update `GodotView.PackUrl` to match if changed |
| `WasmEnableThreads` | Generated templates swap to `2dog.browser-wasm.threads` automatically; older projects upgrading to split packages must update the reference (keeping `.double` if used) |

::: details Shared Web settings
| To change | Property |
| --- | --- |
| Engine build | `TwoDogWebVariant` |
| Godot export preset | `TwoDogWebExportPreset` |
| Shader baking | `TwoDogBakeShaders` |
| Symbols for GDExtensions | `TwoDogWebSideModuleExports` |
| Stack trace symbols | `WasmEmitSymbolMap` |
| Initial memory allocation | `WasmInitialHeapSize` |
:::

### Let Blazor manage the bundle

The Blazor SDK handles loading progress, source maps and compression.
`WasmAppDir`, `TwoDogWebSizeManifest`, `TwoDogWebStripMaps` and
`TwoDogWebPrecompress*` apply to Web and WebXR hosts only.

### Keep the game out of the server build

The client references `2dog.engine`, `2dog.blazor` and the browser runtime.
Keep `PrivateAssets="all"` on the engine, the browser runtime and the
game project. Otherwise the server can inherit Godot build targets.

If `GodotSharp.dll` or `twodog.dll` is missing after publishing, check that
the client reference to `2dog.engine` still has `Publish="true"`.

## Publishing, trimming, and AOT

To compile the browser client ahead of time with Mono, pass
`RunAOTCompilation=true` when you publish the server project.

```bash
dotnet publish MyGame.blazor -c Release -p:RunAOTCompilation=true
```

If the game loads assemblies through reflection,
[preserve them when trimming](/configuration#trimming).

## Experimental WebGPU

To use Forward+ or Mobile, [choose a renderer and bake shaders](/configuration/new-tricks/web-renderers).
To override that choice for one `GodotView`, set
[`RenderingDriver`](/configuration/new-tricks/webgpu#blazor).

See the [Blazor host guide](/hosts/blazor) for `GodotView` setup and hosting.
