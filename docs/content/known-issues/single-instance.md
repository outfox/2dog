---
title: Single Godot Instance
description: "Only one Godot instance may run per assembly load context in 2dog; sequential restart is supported and isolated concurrent hosting is experimental."
tagline: "Learn why one Godot runs per load context, and how to restart it."
---

# Single Godot Instance Per Load Context

If `Engine.Start()` throws `InvalidOperationException` when you start a
second game, shut down the first engine before starting the next one.
Only one engine can run at a time in the same .NET assembly load context.

## Sequential restarts

On desktop, give each engine its own `using` block. Leaving the block
disposes the engine before the next iteration starts.

```csharp
for (int run = 0; run < 2; run++)
{
    using var engine = new twodog.Engine("MyGame");
    engine.Start();
    while (engine.Update()) { }
}
```

Close the first window to start the game again. In the browser, await
`engine.DisposeAsync()` or call `engine.RequestQuit()` and then await
`engine.Completion`. The [Blazor host](/hosts/blazor) uses a fresh canvas
for the next run. See [Engine](/api/engine) for the full lifecycle.

### Restart between test collections

Disable collection parallelism and use the same display mode throughout
a test process. Put headless and rendering fixtures in separate
[test projects](/testing/). Changing the display mode across restarts can
crash Godot.

## Static Fields Across Restarts

If the second run throws `ObjectDisposedException`, check static fields
that hold nodes, resources or packed scenes. Shutdown releases Godot's
objects, but the game assembly stays loaded. A static field can still
point to an object from the previous run.

Create these objects in `_Ready` or clear the fields in `Engine.Exited`.
For a shared resource, you can check its validity before reusing it.

```csharp
private static FastNoiseLite? _noise;
private static FastNoiseLite Noise =>
    GodotObject.IsInstanceValid(_noise) ? _noise : _noise = new FastNoiseLite();
```

## Concurrent Engines

To run two engines at the same time on Windows or Linux, build the
experimental `twodog.hosting` projects from the repository. They aren't
on NuGet and don't support macOS.

Give each engine a separate `AssemblyLoadContext` and a physical copy
of `libgodot`. The engines still share the working directory, environment
variables and process signal handlers.
