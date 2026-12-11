---
title: Blazor
description: "Embed Godot in a Blazor WebAssembly page with GodotView."
tagline: "Learn how to put your Godot game on a Blazor web page."
keywords: "embed Godot in Blazor, Blazor WebAssembly"
---

# Blazor

The Blazor host embeds Godot in a Blazor WebAssembly page through `GodotView`, served by an ASP.NET Core server. Razor components can access Godot objects directly.

## Use It

Run from your Godot project directory (accept `wasm-tools` if offered), then open the printed URL:

```bash
dnx 2dog add --blazor
dotnet run --project MyGame.blazor
```

## Customize It

Edit `MyGame.blazor/Client/Pages/Home.razor`, keeping WebAssembly rendering with prerendering disabled:

```razor
@page "/"
@rendermode @(new InteractiveWebAssemblyRenderMode(prerender: false))

<GodotView Project="MyGame" PluginsInitializer="TwoDogWebBoot.PluginsInitializer()"
           style="width: 100%; height: 100vh;" />
```

- `Started` exposes the engine; `OnFrame` runs every frame; child content renders HTML over the game.

## Publish It

```bash
dotnet publish MyGame.blazor -c Release
```

Browser multithreading (`--web-threads`) is experimental. The generated server sends the required `Cross-Origin-Opener-Policy: same-origin` and `Cross-Origin-Embedder-Policy: require-corp` headers (over HTTPS or `localhost`); see [Web Multithreading](/hosts/web#multithreading).

## Limitations

- Only one engine can run at a time, sharing one thread with Blazor unless experimental multithreading is enabled.
- The [Web host's limitations](/hosts/web#limitations) apply to the client project.

See [Blazor Configuration](/configuration/blazor).
