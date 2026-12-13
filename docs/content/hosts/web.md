---
title: Godot C# Web Export
description: "Web export for Godot C#: publish your game as a static browser site, with WebGL or WebGPU, from the browser-wasm host."
tagline: "Learn how to publish your Godot C# game to the web."
keywords: "Godot web export C#, Godot HTML5 export C#, WebGPU, browser-wasm"
---

# Godot C# Web Export {#web}

Publish your Godot game as a static website. The browser runs both Godot
and your C# code. You can upload the result to a host that serves ordinary
HTML files.

## Play your game locally {#use-it}

Run these commands from the folder containing `project.godot`. Accept the
offer to install `wasm-tools` if prompted. Replace `MyGame.web` with the
host folder that 2dog creates.

```bash
dnx 2dog add --web
dotnet publish MyGame.web
dnx dotnet-serve -- -d dist/MyGame.web
```

Open the URL printed by `dotnet-serve`. Your main scene should appear in
the browser. Look in the browser console for game output.

If you see a
[missing workload error](/troubleshooting#dotnet-restore-failed) during
publish, install `wasm-tools` and repeat the publish command.

## Change the page {#customize-it}

Edit the files in `MyGame.web/wwwroot/` and publish again. The next publish
replaces changes made directly in `dist/`.

## Put the game online {#publish-it}

Upload the contents of `dist/MyGame.web/` to your web host. Keep
`index.html` at the root of the site. Check [compression settings](/configuration/web#precompression)
if your host has an upload limit or players face long downloads.

The default build uses a single thread and WebGL 2 with Godot's
[Compatibility renderer](https://docs.godotengine.org/en/stable/tutorials/rendering/renderers.html).
For Forward+ or Mobile, [select WebGPU and bake shaders](/configuration/new-tricks/web-renderers).

## Multithreading

If your game uses `System.Threading` or `WorkerThreadPool`, you can run
`Main` and Godot's loop on a web worker. The .NET 10 multithreaded browser
runtime is experimental. It requires cross-origin isolation and doesn't
support WebXR.

For a new host, run `dnx 2dog add --web --web-threads`. In an existing
host, set `WasmEnableThreads` to `true` in the [web project](/configuration/web).
You can keep separate threaded and single-threaded hosts for the same game.

Publish again, then serve the site with these two response headers. Set
the same headers on your production server.

```bash
dnx dotnet-serve -- -d dist/MyGame.web \
  -h "Cross-Origin-Opener-Policy: same-origin" \
  -h "Cross-Origin-Embedder-Policy: require-corp"
```

## Limitations

Browsers may require a user gesture or permission before playing audio,
entering fullscreen or starting an XR session. Use [WebXR](/hosts/webxr)
for immersive VR or AR. To put the game inside a Razor component, use
[Blazor](/hosts/blazor).

### GDExtensions

Build each extension as a WebAssembly side module. Choose its entry in
`.gdextension` to match the host.

| Host | Entry | Build requirements |
| --- | --- | --- |
| Single-threaded | `web` | Single-threaded module without `EM_ASM` or `EM_JS` |
| Threaded | `web.wasm32.threads` | Compile with `-pthread` and don't export `thread_local` variables |

Threaded builds keep the extension loaded for the life of the game.
