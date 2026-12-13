---
title: WebXR Configuration
description: "WebXR uses the Web host's pack and compression settings with single-threaded WebGL."
tagline: "Choose build settings for VR and AR in a browser."
---

# WebXR Configuration

Use the [Web host settings](/configuration/web#properties) in
`MyGame.webxr.csproj`. WebXR defaults to Release and uses a single
browser thread with WebGL. Leave `WasmEnableThreads` off. Experimental
WebGPU doesn't apply to WebXR.

If the page loads but the game doesn't enter VR or AR, check
`xr/shaders/enabled.web` in `project.godot` and
[how the scene starts the session](/hosts/webxr#set-up-your-scene).

## Compile ahead of time

To try [Mono AOT](/configuration/web#trimming-and-aot) for one publish,
run this from your project directory.

```bash
dotnet publish MyGame.webxr -c Release -p:RunAOTCompilation=true
```

For smaller downloads, check [precompression](/configuration/web#precompression).
See the [WebXR host guide](/hosts/webxr) for XR shaders and scene setup.
