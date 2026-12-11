---
title: Blazor Configuration
description: "MSBuild configuration for the Blazor WebAssembly client: game packs, native symbols, memory, and SDK-managed compression."
tagline: "Learn how to configure Godot in Blazor, from game packs to compression."
---

# Blazor Configuration

Set 2dog properties in `MyGame.blazor/Client/MyGame.blazor.Client.csproj`, which references `2dog.engine`, `2dog.blazor`, and `2dog.browser-wasm` (or `2dog.browser-wasm.threads` when `WasmEnableThreads=true`).
See [global settings](/configuration#properties) (`GodotProjectDir` is typically `../..` because the client sits two levels deep) and [Web properties](/configuration/web#properties) for shared browser settings (`TwoDogWebVariant`, `TwoDogWebExportPreset`, `TwoDogBakeShaders`, `TwoDogWebSideModuleExports`, `WasmEnableThreads`, `WasmEmitSymbolMap`, `WasmInitialHeapSize`).

## Client properties

Blazor-specific differences from [Web Configuration](/configuration/web#properties):

| Property | Behavior in Blazor |
| --- | --- |
| `TwoDogExportPack` | Exports the pack as a static web asset (`false` uses `wwwroot/godot.pck` in the client) |
| `TwoDogWebPackName` | Default `godot.pck`; update `GodotView.PackUrl` to match if changed |
| `WasmEnableThreads` | Generated templates swap to `2dog.browser-wasm.threads` automatically; older projects upgrading to split packages must update the reference (keeping `.double` if used) |

The Blazor SDK manages bundling, progress, source maps, and compression directly: `WasmAppDir`, `TwoDogWebSizeManifest`, `TwoDogWebStripMaps`, and `TwoDogWebPrecompress*` apply only to Web and WebXR hosts.

Keep the generated package attributes in the client `.csproj`: `PrivateAssets="all"` on `2dog.engine`, `2dog.browser-wasm*`, and the game project prevents Godot build targets from leaking into the server project, while `Publish="true"` on `2dog.engine` keeps `GodotSharp.dll` and `twodog.dll` in the published client.

## Publishing, trimming, and AOT

Publish the server project to include its client:

```bash
dotnet publish MyGame.blazor -c Release -p:RunAOTCompilation=true
```

`RunAOTCompilation` enables Mono's browser AOT compiler. See [Trimming](/configuration#trimming) for reflection-only assemblies.

## Experimental WebGPU

See [WebGPU](/configuration/new-tricks/webgpu#blazor) for `GodotView` renderer settings and fallback, and [Forward+ and Mobile on the web](/configuration/new-tricks/web-renderers) for renderer selection and shader baking.

See the [Blazor host guide](/hosts/blazor) for `GodotView` setup and hosting.
