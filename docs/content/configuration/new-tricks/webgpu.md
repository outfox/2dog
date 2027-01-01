---
title: WebGPU
description: "Configure 2dog's experimental WebGPU driver for Forward+ and Mobile on desktop and web, including browser fallback and adapter limits."
tagline: "Try WebGPU on desktop and web, and learn which adapters and features work."
keywords: "Godot WebGPU, Godot Forward+ browser, Godot C# WebGPU"
---

# WebGPU

Use WebGPU to run Forward+ or Mobile in a browser, or to try the same
graphics driver on desktop. It is experimental and off by default.

For a web game, start by [selecting the renderer and baking its shaders](./web-renderers).
Choosing Forward+ or Mobile for the web selects WebGPU in packages that
include it. Compatibility uses WebGL 2.

## Desktop

On Windows, Linux or macOS 13 and later, try WebGPU for one run before
changing your project settings. This example uses a Forward+ project.

```bash
dotnet run --project MyGame.2dog -- --rendering-driver webgpu
```

For Mobile, append `--rendering-method mobile`. To keep WebGPU for future
runs, set the driver for each desktop platform in `project.godot`.

```ini
[rendering]

renderer/rendering_method="forward_plus"
rendering_device/driver="webgpu"
rendering_device/driver.windows="webgpu"
rendering_device/driver.linuxbsd="webgpu"
rendering_device/driver.macos="webgpu"
```

Check for separate `.web` or `.mobile` overrides if another platform uses
a different renderer. Android reports an error if you request WebGPU.

For desktop exports, enable `shader_baker/enabled` and choose `webgpu`
as the preset driver or [list it alongside other drivers](/configuration#shader-baking)
in `TwoDogBakeShaders` to include translated shaders in the pack. Desktop
packages include Dawn, the native WebGPU implementation, and its compiler
files. Dawn loads when selected and caches pipelines for the device.
Headless imports and exports don't need a WebGPU device.

## Browser requirements

Serve the game over HTTPS or use localhost for development. The browser
must support WebGPU in a secure context. In Firefox on Linux, check
`dom.webgpu.enabled` in `about:config` if WebGPU is unavailable.

If the browser can't provide an adapter or create a device at startup,
2dog logs a warning and runs the same pack in Compatibility. Test this
path before shipping. The fallback can't recover a device lost during play.

For immersive VR or AR, use the [WebXR host](/hosts/webxr) with WebGL.

### Web host

Normally the host reads `renderer/rendering_method.web`. To override it
for one page, set these entries in `GODOT_CONFIG` in `wwwroot/index.html`
before creating `Engine`. For Mobile, change `forward_plus` to `mobile`.

```javascript
'renderingDriver': 'webgpu',
'args': ['--rendering-driver', 'webgpu', '--rendering-method', 'forward_plus'],
```

To test what players without WebGPU will see, force Compatibility.
In browsers, `opengl3` selects WebGL 2.

```javascript
'renderingDriver': 'opengl3',
'args': ['--rendering-driver', 'opengl3', '--rendering-method', 'gl_compatibility'],
```

### Blazor

Set `RenderingDriver="webgpu"` on `GodotView` for Forward+. For Mobile,
also pass `--rendering-method mobile` in `Args`.

If you omit `RenderingDriver`, the view checks `Args` for
`--rendering-driver webgpu` and otherwise uses the project's web renderer.
If device creation fails, the view ignores renderer flags in `Args` and
starts in Compatibility.

### Threaded builds

Use a threaded browser package with WebGPU support, set `WasmEnableThreads`
to `true` and serve the [cross-origin isolation headers](/hosts/web#multithreading)
required for shared memory.

::: details Which thread owns the device?
The .NET worker running Godot acquires the device and queue. The page then
transfers the canvas to that worker. Other workers send GPU work to it,
including during shader compilation. Input and layout stay on the main
thread. A host that supplies its own main-thread device keeps ownership.

In Blazor, later views reuse the device. Canceling initialization releases
an unclaimed device.
:::

## Double precision

For large worlds, choose a double-precision package with WebGPU support.
Older double-precision browser packages on the 4.7 line support WebGL alone.

Godot splits each transform into two floats and combines them in the vertex
shader to preserve precision far from the origin. At startup, a compute
test checks that the shader compiler keeps the less significant part.

If the test fails, browsers switch to Compatibility. Desktop builds switch
to OpenGL 3 when `rendering/rendering_device/fallback_to_opengl3` is on.
Otherwise startup fails.

## Adapter and shader limits

If effects are missing, check which renderer started. Put this line
in the `_Ready()` method of a node in your main scene. In a web build,
look for the result in the browser console.

```csharp
GD.Print(RenderingServer.GetCurrentRenderingMethod());
```

If you see `gl_compatibility`, check the startup log for a WebGPU warning
and review the [browser requirements](#browser-requirements).

A result of `mobile` after requesting Forward+ can mean the GPU offers
fewer than 40 sampled textures or 10 storage buffers per shader stage.
2dog logs a warning and switches to Mobile. A material that exceeds the
device's texture limit fails to compile. Check the log for the limit.

### Missing effects in Forward+

Check whether the adapter supports
[`texture-formats-tier2`](https://gpuweb.github.io/gpuweb/#texture-formats-tier2).
This feature lets shaders read and write the same RGBA storage texture.

| Effect | What happens without tier 2 |
| --- | --- |
| SDFGI and VoxelGI | Godot disables both and logs a warning. |
| Compute depth of field | Godot uses Mobile's raster effect. |
| Screen-space indirect lighting (SSIL) | Godot disables it on tier 1 devices. |

SSIL needs 8-bit storage with read and write access. Devices without either
tier can still run SSIL because 2dog promotes that storage to 32 bits.

### Writing shaders for WebGPU

Forward+ uses up to four lightmaps and two VoxelGI volumes per frame. It
keeps lightmap data in a uniform buffer to fit the device's binding limits.

If a storage texture format lacks native read and write support, use an R32
format or separate input and output textures. Overlapping writable storage
buffer bindings are rejected.

WebGPU doesn't support image atomics, multiview, ray tracing or GPU
timestamp and memory statistics in 2dog. It caches translated WGSL shaders,
but the GPU still compiles pipelines at runtime.

## Readback in browsers

Browsers cannot block on a synchronous GPU download. 2dog keeps CPU copies
of uploaded MultiMesh instance buffers, mesh surfaces and 2D texture data
so their ordinary resource getters can return data immediately. These copies
consume additional CPU memory.

- Accessing a mesh's raw RenderingDevice buffer RID releases its CPU copy.
  Subsequent surface queries may return empty or older data.
- Accessing a MultiMesh's raw buffer RID hands ownership to the GPU. Disable
  physics interpolation, use a custom AABB and update the full buffer or use
  compute shaders. Individual instance setters and getters are unavailable
  until the buffer is reallocated.
- For GPU-generated data use `RenderingDevice.BufferGetDataAsync()` or
  `RenderingDevice.TextureGetDataAsync()`. Synchronous buffer reads can
  initially be empty and subsequently return the last completed download.
- `ViewportTexture.GetImage()` can return `null` while a screenshot is
  downloading. Retry on later frames until an image arrives. Each new
  screenshot requires another download.
