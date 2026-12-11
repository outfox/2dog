---
title: Godot C# Web Export
description: "Web export for Godot C#: publish your game as a static browser site, with WebGL or WebGPU, from the browser-wasm host."
tagline: "Learn how to publish your Godot C# game to the web."
keywords: "Godot web export C#, Godot HTML5 export C#, WebGPU, browser-wasm"
---

# Web

The Web host is a `browser-wasm` host that runs Godot and your C# game in a browser as a static site with no server-side code.

## Use It

Run from your Godot project directory (accept `wasm-tools` if offered), then open the printed URL:

```bash
dnx 2dog add --web
dotnet publish MyGame.web
dnx dotnet-serve -- -d dist/MyGame.web
```

Game output appears in the browser console.

## Customize It

Edit `MyGame.web/wwwroot/` to customize the page, then republish. GDExtensions need a single-threaded WebAssembly side module under `web` in `.gdextension` (no `EM_ASM` or `EM_JS`).

## Publish It

Upload `dist/MyGame.web/` to any static web host. See [Precompression](/configuration/web#precompression) for Brotli/gzip settings to match your server. Only [multithreading](#multithreading) requires cross-origin isolation headers.

## Multithreading

::: warning Experimental
.NET 10 marks its multithreaded browser runtime as experimental.
:::

Scaffold a threaded host with `dnx 2dog add --web --web-threads` (or enable `WasmEnableThreads`; see [Web Configuration](/configuration/web)). One project can ship threaded and single-threaded hosts side by side.

`Main` and Godot's main loop run on a Web Worker, enabling `System.Threading` and `WorkerThreadPool`. Serve cross-origin isolated with COOP/COEP headers:

```bash
dnx dotnet-serve -- -d dist/MyGame.web -h "Cross-Origin-Opener-Policy: same-origin" -h "Cross-Origin-Embedder-Policy: require-corp"
```

The threaded engine has no WebXR. GDExtensions need `-pthread` side modules under `web.wasm32.threads`, cannot export `thread_local` variables, and are never unloaded.

## Limitations

- Single-threaded by default unless [multithreading](#multithreading) is enabled.
- Defaults to WebGL 2 with Godot's [Compatibility renderer](https://docs.godotengine.org/en/stable/tutorials/rendering/renderers.html). For experimental WebGPU, Forward+, and Mobile renderers, see [WebGPU](/configuration/new-tricks/webgpu) and [Web Renderers](/configuration/new-tricks/web-renderers).
- Audio, fullscreen, and XR follow browser permission and user-gesture rules.

For VR/AR, use [WebXR](/hosts/webxr). For Razor components, use [Blazor](/hosts/blazor). See [Web Configuration](/configuration/web).
