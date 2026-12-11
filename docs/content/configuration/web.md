---
title: Web Configuration
description: "MSBuild properties for browser-wasm hosts: native variants, game packs, symbols, compression, and Mono AOT."
tagline: "Learn how to tune your browser build: packs, compression and AOT."
keywords: "Godot C# web export, WebGPU, Mono AOT, GDExtension on web, browser-wasm"
---

# Web Configuration

Set properties in `MyGame.web.csproj`, which references `2dog.engine` and `2dog.browser-wasm`. Generated hosts target `RuntimeIdentifier=browser-wasm` and default to Release; pass `-c Debug` for a Debug build.
See [global settings](/configuration#properties) for `GodotProjectDir`, analyzers, and import controls.

## Properties

| Property | Default | Purpose |
| --- | --- | --- |
| `TwoDogWebVariant` | Follows [configuration](/build-variants) | Native engine variant: `debug` or `release` |
| `WasmAppDir` | `AppBundle/` (`../dist/$(MSBuildProjectName)` in generated hosts) | Output directory for the finalized web bundle |
| `TwoDogExportPack` | `true` | Export game content; `false` uses an existing `wwwroot/godot.pck` |
| `TwoDogWebExportPreset` | `Web` | Preset in `export_presets.cfg` |
| `TwoDogWebPackName` | `godot.pck` | Deployed pack filename (match the pack URL in `index.html`) |
| `TwoDogBakeShaders` | `forward_plus;mobile` on baking-enabled WebGPU presets | Rendering methods to bake; pass one method to shrink the pack or `none` to skip |
| `TwoDogWebSizeManifest` | `true` | Write `twodog.sizes.json` for loading progress |
| `TwoDogWebStripMaps` | `true` with `release` engine | Remove JavaScript source maps |
| `TwoDogWebPrecompress` | `true` under `dotnet` CLI | Write Brotli (`.br`) and gzip (`.gz`) copies of large bundle files |
| `TwoDogWebPrecompressLevel` | `Optimal` | `Optimal`, `Fastest`, `SmallestSize`, or `NoCompression` (case-insensitive) |
| `TwoDogWebPrecompressFormats` | `br;gz` | Precompressed formats to emit: `br`, `gz`, or `br;gz` |
| `TwoDogWebPrecompressKeepOriginals` | `true` | `false` drops uncompressed engine, pack, and .NET binaries; requires `gz` ([upload limits](#web-hosting-with-upload-limits)) |
| `TwoDogWebSideModuleExports` | `true` | Export native symbols used by GDExtensions |
| `WasmEnableThreads` | `false` | Link the experimental [multithreaded](/hosts/web#multithreading) runtime and engine |
| `TwoDogWebSideModuleTableSlots` | `16384` | With threads: function table slots reserved for GDExtension side modules |
| `WasmEmitSymbolMap` | `false` in Release, `true` otherwise | Include native symbols for stack traces; explicit values override the default |
| `WasmInitialHeapSize` | `256MB` | Initial heap allocation (can grow) |
| `TwoDogWebGpuCachePath` | System temp directory | Writable Emscripten port cache for WebGPU |

`2dog.browser-wasm` restores both `debug` and `release` natives; missing payloads fail the build.

## Experimental WebGPU

See [WebGPU](/configuration/new-tricks/webgpu#web-host) for browser requirements, boot overrides, and Compatibility fallback, and [Forward+ and Mobile on the web](/configuration/new-tricks/web-renderers) for renderer selection and shader baking.

## Precompression

`dotnet publish` writes `.br` and `.gz` copies beside large bundle files (Visual Studio's MSBuild skips this step) and cleans up stale copies when formats change or `TwoDogWebPrecompress=false`.

| Server capability | Recommended settings |
| --- | --- |
| Serves precompressed files (e.g. Caddy `precompressed`, nginx `gzip_static`/`brotli_static`) | Defaults, or set `TwoDogWebPrecompressFormats` to `br` or `gz` |
| Compresses responses dynamically (e.g. `dotnet-serve -b -z`) | `TwoDogWebPrecompress=false` |
| Compresses nothing | Defaults, plus [compression in the page](#compression-in-the-page) |
| Compresses nothing and caps upload size | [Gzip-only deploy](#web-hosting-with-upload-limits) |

### Compression in the page

For static hosts that never compress responses, enable client-side gzip inflation via [`DecompressionStream`](https://developer.mozilla.org/docs/Web/API/DecompressionStream) in `wwwroot/index.html` (Chrome's `DecompressionStream` does not support Brotli):

```javascript
const TWODOG_PCK_GZ = true;
```

The loader fetches `.gz` copies of `godot.wasm`, `godot.pck`, and `_framework/` binaries (falling back to originals if missing); scripts and HTML stay uncompressed. Do not enable on servers that already compress responses.

## Web hosting with upload limits

An empty uncompressed bundle is ~70 MB (plus 10–15 MB per compressed engine copy). To fit tight host upload caps (~18–20 MB for an empty project), ship gzip copies only:

```xml
<PropertyGroup>
  <TwoDogWebPrecompressFormats>gz</TwoDogWebPrecompressFormats>
  <TwoDogWebPrecompressKeepOriginals>false</TwoDogWebPrecompressKeepOriginals>
</PropertyGroup>
```

Publish automatically enables `TWODOG_PCK_GZ` in the output `index.html` (leaving `wwwroot/index.html` untouched) and fails if `gz` is omitted.

::: warning Trade-off: upload size vs. player downloads
This reduces **upload** size, not player download size: players download larger gzip files instead of Brotli, and browsers without `DecompressionStream` have no uncompressed fallback. Prefer a full deploy whenever your host allows it.
:::

## Trimming and AOT

Browser publishes are trimmed; see [Trimming](/configuration#trimming) to root reflection-only assemblies.

Browser hosts run on Mono, so enable Mono's [AOT compiler](https://learn.microsoft.com/aspnet/core/blazor/webassembly-build-tools-and-aot) (`RunAOTCompilation`, not `PublishAot`) for `dotnet publish`:

```xml
<PropertyGroup>
  <RunAOTCompilation>true</RunAOTCompilation>
</PropertyGroup>
```

Pass `-p:RunAOTCompilation=true` for a single publish.

See the [Web host guide](/hosts/web) for serving and deploying `dist/MyGame.web/`.
