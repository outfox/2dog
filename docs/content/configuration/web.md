---
title: Web Configuration
description: "MSBuild properties for browser-wasm hosts: native variants, game packs, symbols, compression, and Mono AOT."
tagline: "Learn how to tune your browser build: packs, compression and AOT."
keywords: "Godot C# web export, WebGPU, Mono AOT, GDExtension on web, browser-wasm"
---

# Web Configuration

To try a debug build, run this from your game directory. The generated
[Web host](/hosts/web) normally publishes a Release build.

```bash
dotnet publish MyGame.web -c Debug
```

For a lasting change, set properties in `MyGame.web/MyGame.web.csproj`.
The project targets `browser-wasm` and references `2dog.engine` and
`2dog.browser-wasm`. For the game directory, analyzers and import controls,
see [global settings](/configuration#properties).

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

The build needs both the `debug` and `release` engine files, even when
you publish just one configuration. Restore `2dog.browser-wasm` if
either is missing.

## Experimental WebGPU

To use [Forward+ or Mobile on the web](/configuration/new-tricks/web-renderers),
set the web renderer in `project.godot` and bake shaders. If the browser
starts in Compatibility instead, check the
[WebGPU requirements](/configuration/new-tricks/webgpu#browser-requirements).

## Precompression

Start with your server's compression settings. By default the `dotnet`
CLI publishes Brotli (`.br`) and gzip (`.gz`) copies beside large files.
Visual Studio's MSBuild skips this step.

Changing formats or setting `TwoDogWebPrecompress` to `false` removes stale
copies on the next publish.

| Server capability | Recommended settings |
| --- | --- |
| Serves precompressed files (e.g. Caddy `precompressed`, nginx `gzip_static`/`brotli_static`) | Defaults, or set `TwoDogWebPrecompressFormats` to `br` or `gz` |
| Compresses responses dynamically (e.g. `dotnet-serve -b -z`) | `TwoDogWebPrecompress=false` |
| Compresses nothing | Defaults, plus [compression in the page](#compression-in-the-page) |
| Compresses nothing and caps upload size | [Gzip-only deploy](#web-hosting-with-upload-limits) |

### Compression in the page

If the server doesn't compress responses, let the browser unpack gzip
files with [`DecompressionStream`](https://developer.mozilla.org/docs/Web/API/DecompressionStream).
Keep `gz` in `TwoDogWebPrecompressFormats`. In
`MyGame.web/wwwroot/index.html`, change the existing constant before
publishing again.

```javascript
const TWODOG_PCK_GZ = true;
```

The loader requests the `.gz` copies of `godot.wasm`, `godot.pck` and
the `_framework/` binaries. If a copy is missing, it tries the original.
The page loads scripts and HTML as usual. Leave this option off if the
server already compresses responses.

## Web hosting with upload limits

If the site rejects your upload for being too large, you can publish just
the gzip copies of the engine, game pack and .NET binaries. An empty
project can drop from about 70 MB uncompressed to 18 to 20 MB.

Keep the full bundle if your host allows it. With gzip alone, players
lose the smaller Brotli downloads and browsers without `DecompressionStream`
can't fall back to uncompressed files.

To use gzip alone, add this property group to the web project.

```xml
<PropertyGroup>
  <TwoDogWebPrecompressFormats>gz</TwoDogWebPrecompressFormats>
  <TwoDogWebPrecompressKeepOriginals>false</TwoDogWebPrecompressKeepOriginals>
</PropertyGroup>
```

Publishing turns on `TWODOG_PCK_GZ` in the output `index.html`. It leaves
`wwwroot/index.html` unchanged. If you drop the originals, `gz` must be
among the selected formats or the publish fails.

## Trimming and AOT

Browser builds [trim unused code](/configuration#trimming) by default.
If you load an assembly through reflection, mark it for preservation.

To try Mono's [ahead-of-time compiler](https://learn.microsoft.com/aspnet/core/blazor/webassembly-build-tools-and-aot)
for one publish, pass `-p:RunAOTCompilation=true`. For future publishes,
add the following to the project. Browser builds use `RunAOTCompilation`
in place of `PublishAot`.

```xml
<PropertyGroup>
  <RunAOTCompilation>true</RunAOTCompilation>
</PropertyGroup>
```

See the [Web host guide](/hosts/web) for serving and deploying `dist/MyGame.web/`.
