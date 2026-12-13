---
title: WebXR Configuration
description: "MSBuild configuration for WebXR hosts, using the Web host's browser engine, pack, compression, and AOT settings."
tagline: "Learn how to configure your WebXR builds for VR and AR in the browser."
---

# WebXR Configuration

Use the [Web host settings](/configuration/web#properties) in
`MyGame.webxr.csproj`. WebXR defaults to Release and uses a single
browser thread with WebGL. Leave `WasmEnableThreads` off. Experimental
WebGPU doesn't apply to WebXR.

## Compile ahead of time

To try [Mono AOT](/configuration/web#trimming-and-aot) for one publish,
run this from your project directory.

```bash
dotnet publish MyGame.webxr -c Release -p:RunAOTCompilation=true
```

For smaller downloads, check [precompression](/configuration/web#precompression).
See the [WebXR host guide](/hosts/webxr) for XR shaders and scene setup.
