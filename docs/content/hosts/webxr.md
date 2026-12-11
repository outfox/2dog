---
title: WebXR
description: "Run Godot VR and AR in the browser with WebXR and the WebXR Layers polyfill."
tagline: "Learn how to bring Godot VR and AR to the browser."
keywords: "Godot WebXR C#, Godot VR in the browser, WebXR"
---

# WebXR

The WebXR host is a `browser-wasm` host with Godot's WebXR support enabled and
the WebXR Layers polyfill included.

## Use It

Run these commands from your Godot project directory (accept `wasm-tools` if
offered):

```bash
dnx 2dog add --webxr
dotnet publish MyGame.webxr
dnx dotnet-serve -- -d dist/MyGame.webxr
```

## Set Up Your Scene

Enable web XR shaders in `project.godot`:

```ini
[xr]
shaders/enabled.web=true
```

Add an `XROrigin3D` with an `XRCamera3D`, start Godot's `WebXRInterface` from a
user gesture (such as a button press), and enable `Viewport.UseXR` when the
session starts.

## Requirements

- An XR-capable browser and device, or the
  [Immersive Web Emulator](https://chromewebstore.google.com/detail/immersive-web-emulator/cgffilbpcibhmcfbgggfhfolhkfbhmik).
- HTTPS when served outside `localhost`.

## Limitations

- Single-threaded only (`--web-threads` applies only to Web and Blazor hosts).
- The [Web host's limitations](/hosts/web#limitations) also apply.

See [WebXR Configuration](/configuration/webxr).
