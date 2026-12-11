---
title: WebGPU
description: "Configure 2dog's experimental WebGPU driver for Forward+ and Mobile on desktop and web, including browser fallback and adapter limits."
tagline: "Try WebGPU on desktop and web, and learn which adapters and features work."
keywords: "Godot WebGPU, Godot Forward+ browser, Godot C# WebGPU"
---

# WebGPU

WebGPU is opt-in and supports Forward+ and Mobile on Windows, Linux, macOS (13+), and browser runtimes (including threaded 4.8 packages).

2dog keeps your existing renderer defaults. WebGPU is unsupported on Android (fails with an error) and outside the scope of WebXR immersive rendering. Double-precision WebGPU requires a 4.8 double-precision package with WebGPU support (4.7 double-precision runtimes use WebGL only). Native threading remains supported; headless imports and exports do not require a WebGPU device.

## Desktop

Pass `--rendering-driver webgpu` for Forward+, adding `--rendering-method mobile` for Mobile:

```bash
dotnet run --project MyGame.2dog -- --rendering-driver webgpu
```

Or configure both renderer and driver in `project.godot` (set `.web` and `.mobile` overrides explicitly if present):

```ini
[rendering]

renderer/rendering_method="forward_plus"
rendering_device/driver="webgpu"
rendering_device/driver.windows="webgpu"
rendering_device/driver.linuxbsd="webgpu"
rendering_device/driver.macos="webgpu"
```

Native Dawn loads only when selected; desktop packages include Dawn, compiler sidecars, and notices. For desktop exports, enable `shader_baker/enabled=true` and select `webgpu` as the preset's driver so shaders are baked into the pack instead of compiled on first launch. Dawn also caches device-specific pipelines locally.

## Browser requirements

Browser packages ship both WebGPU and WebGL. WebGPU requires a secure context and browser support (on Linux Firefox, verify `dom.webgpu.enabled` in `about:config`).

The project's `renderer/rendering_method.web` selects WebGPU for Forward+ and Mobile, or WebGL for Compatibility (default). See [Forward+ and Mobile on the web](/configuration/new-tricks/web-renderers) for `project.godot` configuration and **shader baking**.

For threaded WebGPU, set `WasmEnableThreads=true` with a supported threaded 4.8 browser package and serve with cross-origin isolation headers (`COOP`/`COEP`) for shared Wasm memory. In threaded builds, the .NET worker running Godot owns the WebGPU device and queue, and the shell transfers the canvas to it after device acquisition so Godot encodes and submits frames directly while input and layout stay on the main thread. Other workers route GPU work to the owner worker, even during shader compilation. Hosts supplying their own main-thread device retain device ownership.

### Web host

To request WebGPU explicitly, set `GODOT_CONFIG` in `wwwroot/index.html` before creating `Engine` (replace `forward_plus` with `mobile` for Mobile):

```javascript
'renderingDriver': 'webgpu',
'args': ['--rendering-driver', 'webgpu', '--rendering-method', 'forward_plus'],
```

The shell acquires a device before initializing Godot. If WebGPU is unavailable, no adapter is found, or adapter/device creation fails, the shell logs a warning and starts `opengl3` + `gl_compatibility` with the same runtime and pack. This fallback runs only before startup (it does not recover from mid-run device loss), so content must also work under Compatibility.

To force Compatibility regardless of `project.godot`:

```javascript
'renderingDriver': 'opengl3',
'args': ['--rendering-driver', 'opengl3', '--rendering-method', 'gl_compatibility'],
```

`opengl3` maps to WebGL 2 (OpenGL ES 3.0) in browsers.

### Blazor

Set `RenderingDriver="webgpu"` on `GodotView` for Forward+, adding `--rendering-method mobile` to `Args` for Mobile (`--rendering-driver webgpu` in `Args` also works when `RenderingDriver` is unset). Otherwise, `renderer/rendering_method.web` decides.

Without a WebGPU device, `GodotView` logs a warning and starts `opengl3` + `gl_compatibility`, ignoring renderer flags in `Args`. Subsequent views reuse the acquired device; cancelled initialization releases an unclaimed device.

## Double precision

Double-precision WebGPU runtimes preserve Godot's large-world emulation by splitting each transform into two floats and reconstructing it in the vertex shader, giving WebGPU better far-origin precision on the web than Compatibility (WebGL).

On device creation, a short compute self-test verifies the shader compiler preserves the low float half. Adapters that fail cannot run WebGPU: desktop falls back to OpenGL 3 if `rendering/rendering_device/fallback_to_opengl3` is enabled (otherwise errors), and browsers warn and start Compatibility (WebGL).

## Adapter and shader limits

WebGPU Forward+ binds a compact scene (4 lightmaps and 2 VoxelGIs per frame instead of 8, with lightmap data in a uniform buffer) to stay within Safari's 44 sampled textures and Chrome/Metal's 10 storage buffers per stage. Forward+ requires at least 40 sampled textures and 10 storage buffers per stage; below that, Godot warns once and falls back to Mobile (`RenderingServer.GetCurrentRenderingMethod()` returns `mobile`). Materials exceeding an adapter's texture limit fail to compile and log the limit.

Feature constraints:

- **SDFGI, VoxelGI, and compute depth of field** require [`texture-formats-tier2`](https://gpuweb.github.io/gpuweb/#texture-formats-tier2) for in-place RGBA8/16/32 storage textures (exposed on desktop Chrome, not Firefox or lavapipe). Without it, Forward+ disables SDFGI/VoxelGI with one warning and uses Mobile's raster depth of field.
- **SSIL** needs 8-bit read/write storage, available either without `texture-formats-tier1` (promoted to 32-bit) or with `tier2`; adapters with `tier1` only disable SSIL with one warning.
- **Unsupported:** image atomics, multiview, ray tracing, GPU timestamp/memory stats, and overlapping writable storage-buffer bindings (rejected rather than redirected).
- **Storage textures:** read/write formats require native support; otherwise use R32 formats or separate read/write resources.
- **Caching:** translated WGSL is cached; GPU pipeline compilation still happens at runtime.
