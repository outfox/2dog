---
title: Single Godot Instance
description: "Only one Godot instance may run per assembly load context in 2dog; sequential restart is supported and isolated concurrent hosting is experimental."
tagline: "Learn why one Godot runs per load context, and how to restart it."
---

# Single Godot Instance Per Load Context

Only one Godot instance can run in an assembly load context at a time. Starting a second instance throws `InvalidOperationException`:

```csharp
using var engine1 = new Engine("MyGame");
engine1.Start();

using var engine2 = new Engine("MyGame");
engine2.Start(); // Throws InvalidOperationException
```

## Sequential Restarts

Sequential restart is supported on desktop and in the browser (for example, the [Blazor host](/hosts/blazor) restarts on a fresh canvas). Dispose the running `Engine` before starting the next one – synchronously on desktop (`using` / `Dispose()`), or asynchronously in the browser (`RequestQuit()` + `await Completion`, or `await DisposeAsync()`). See [`twodog.Engine`](/api/engine) for the full shutdown and restart lifecycle.

Sequential restarts let test collections spin up fresh engines in one process, provided every fixture shares the same display mode. Keep headless and rendering fixtures in separate test projects (changing display modes across native restarts can crash Godot) and disable collection parallelization; see [Testing](/testing/).

## Static Fields Across Restarts

Shutdown automatically releases every Godot object created by that engine (no manual GC is needed), **without** reloading the game assembly. Static fields retain references to now-disposed Godot objects (`Resource`, `Node`, `PackedScene`, etc.) and throw `ObjectDisposedException` in the next engine. Create them per instance (for example, in `_Ready`), reset them from `Engine.Exited`, or guard them with `GodotObject.IsInstanceValid`:

```csharp
private static FastNoiseLite? _noise;
private static FastNoiseLite Noise =>
    GodotObject.IsInstanceValid(_noise) ? _noise : _noise = new FastNoiseLite();
```

## Concurrent Engines

The repository includes experimental, unpublished `twodog.hosting*` projects for concurrent desktop engines. Each instance requires its own `AssemblyLoadContext` and physical copy of `libgodot`; CWD, environment variables, and signal handlers remain process-global, and macOS hosting is unsupported.
