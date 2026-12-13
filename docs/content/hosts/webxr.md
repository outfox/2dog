---
title: WebXR
description: "Run Godot VR and AR in the browser with WebXR and the WebXR Layers polyfill."
tagline: "Learn how to bring Godot VR and AR to the browser."
keywords: "Godot WebXR C#, Godot VR in the browser, WebXR"
---

# WebXR

Use the WebXR host to start a VR or AR session from your game in a
browser. It includes Godot's WebXR support and the WebXR Layers polyfill.
Keep this host single-threaded.

## Prepare the scene {#set-up-your-scene}

Enable XR shaders for the web in `project.godot` before publishing.

```ini
[xr]
shaders/enabled.web=true
```

1. Add an `XROrigin3D` with an `XRCamera3D` to your scene.
2. Start `WebXRInterface` from a user gesture, such as a button press.
3. Enable `Viewport.UseXR` when the session starts.

## Try it locally {#use-it}

From your Godot project directory, add the host and publish the game.
Accept the offer to install `wasm-tools` if prompted.

```bash
dnx 2dog add --webxr
dotnet publish MyGame.webxr
dnx dotnet-serve -- -d dist/MyGame.webxr
```

## Requirements

Open the printed URL in an XR-capable browser on a supported device, or
use the [Immersive Web Emulator](https://chromewebstore.google.com/detail/immersive-web-emulator/cgffilbpcibhmcfbgggfhfolhkfbhmik).
Serve the game over HTTPS when testing outside `localhost`.

## Limitations

The `--web-threads` option applies to Web and Blazor hosts. The other
[Web host limitations](/hosts/web#limitations) also apply to WebXR.
See [WebXR Configuration](/configuration/webxr).
