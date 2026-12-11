---
title: WebXR Configuration
description: "MSBuild configuration for WebXR hosts, using the Web host's browser engine, pack, compression, and AOT settings."
tagline: "Learn how to configure your WebXR builds for VR and AR in the browser."
---

# WebXR Configuration

Set properties in `MyGame.webxr.csproj`. WebXR shares [browser build properties](/configuration/web#properties), [precompression](/configuration/web#precompression), and [trimming and Mono AOT](/configuration/web#trimming-and-aot) with the Web host, and defaults to Release.

```bash
dotnet publish MyGame.webxr -c Release -p:RunAOTCompilation=true
```

WebXR has no MSBuild properties of its own. `WasmEnableThreads` and experimental WebGPU from [Web Configuration](/configuration/web) do not apply to WebXR.

See the [WebXR host guide](/hosts/webxr) for XR shaders, scene setup, and deployment.
