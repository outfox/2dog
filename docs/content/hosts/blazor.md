---
title: Blazor
description: "Embed Godot in a Blazor WebAssembly page with GodotView."
tagline: "Learn how to put your Godot game on a Blazor web page."
keywords: "embed Godot in Blazor, Blazor WebAssembly"
---

# Blazor

To place a game alongside Razor components, put a `GodotView` in a
Blazor WebAssembly page. Your components can access Godot objects directly.
ASP.NET Core serves the page. For a static site, use the [Web host](/hosts/web).

## Run the page {#use-it}

Run these commands from the game directory. Install `wasm-tools` if
prompted, then open the URL printed by the server.

```bash
dnx 2dog add --blazor
dotnet run --project MyGame.blazor
```

## Customize It

Open `MyGame.blazor/Client/Pages/Home.razor`. Keep prerendering off so
`GodotView` starts in the browser.

```razor
@page "/"
@rendermode @(new InteractiveWebAssemblyRenderMode(prerender: false))

<GodotView Project="MyGame" PluginsInitializer="TwoDogWebBoot.PluginsInitializer()"
           style="width: 100%; height: 100vh;" />
```

Use `Started` to get the engine and `OnFrame` to run code each frame.
To draw HTML over the game, change the self-closing tag to a pair of
`<GodotView>` and `</GodotView>` tags and put your content between them.

## Publish the server and client {#publish-it}

```bash
dotnet publish MyGame.blazor -c Release
```

## Limitations

One engine runs at a time. By default it shares the Blazor thread.
The [Web host limitations](/hosts/web#limitations) apply to the client.

For [experimental multithreading](/hosts/web#multithreading), add the host
with `--web-threads`. The generated server sends the required cross-origin
isolation headers. Serve the app over HTTPS or `localhost`.

See [Blazor Configuration](/configuration/blazor) for client settings.
