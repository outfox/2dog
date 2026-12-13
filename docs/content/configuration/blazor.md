---
title: Blazor Configuration
description: "MSBuild configuration for the Blazor WebAssembly client: game packs, native symbols, memory, and SDK-managed compression."
tagline: "Learn how to configure Godot in Blazor, from game packs to compression."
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

Publish the server project to include its client:

```bash
dotnet publish MyGame.blazor -c Release -p:RunAOTCompilation=true
```

`RunAOTCompilation` enables Mono's browser AOT compiler. See [Trimming](/configuration#trimming) for reflection-only assemblies.

## Experimental WebGPU

See [WebGPU](/configuration/new-tricks/webgpu#blazor) for `GodotView` renderer settings and fallback, and [Forward+ and Mobile on the web](/configuration/new-tricks/web-renderers) for renderer selection and shader baking.

See the [Blazor host guide](/hosts/blazor) for `GodotView` setup and hosting.
