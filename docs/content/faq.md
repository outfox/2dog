---
title: FAQ
description: "Frequently asked questions about 2dog: how it differs from godot-dotnet, GodotSharp compatibility, separate tool and engine packages, and frame rate caps in the browser."
tagline: "Curious about 2dog? Find quick answers to the most common questions."
---

# FAQ

## How does 2dog relate to GodotSharp and `godot-dotnet`?

Keep using GodotSharp for your game scripts. 2dog includes GodotSharp and
Godot's C# source generators, so `GD`, `Node`, `[Export]` and signals work
as usual.

Use 2dog when you want a .NET app to start Godot. For example, you can
embed a game in a desktop UI, publish it for a browser or run it under
`dotnet test`. In a regular Godot game, Godot starts first and loads .NET.

```text
Classic Godot (godot-mono)          2dog
godot-mono  <- drives engine        your .NET app  <- drives engine
├── GodotSharp (your code)          └── libgodot
└── GDExtensions                        ├── GodotSharp (your code)
                                        └── GDExtensions
```

For a native GDExtension written in .NET, see
[`godot-dotnet`](https://github.com/godotengine/godot-dotnet). It provides
bindings for extensions that Godot loads. 2dog plans to adopt these bindings
when they cover the GodotSharp features it uses.

## Why is the library (`2dog.engine`) separate from `2dog`?

Reference `2dog.engine` in your host project. Use `2dog` on the command
line and `2dog.templates` with `dotnet new`. All three ship together.

If you see [`NU1213`](https://learn.microsoft.com/nuget/reference/errors-and-warnings/nu1213),
check for a `PackageReference` to `2dog`. NuGet can't use a .NET tool as a
library. [`dnx 2dog add`](/cli/add) creates a host with the library reference
already in place.

## Why does the browser build never exceed my display's refresh rate?

The browser schedules Godot's frames with `requestAnimationFrame`. On a
60 Hz display you normally get at most 60 frames per second. Turning off
vsync in Godot won't raise that limit. The `application/run/max_fps`
setting can lower it.

### Benchmark at a higher frame rate

Restore the browser defaults after measuring. Running uncapped can
increase power consumption.

#### Chrome and Edge

Close existing browser windows before launching with these flags, or use
a separate profile such as `--user-data-dir=/tmp/2dog-bench`.

```text
--disable-frame-rate-limit --disable-gpu-vsync
```

#### Firefox

In `about:config`, set `layout.frame_rate` to `0`. Set it back to `-1`
to restore vsync.

#### Safari

Safari can use the display's refresh rate, such as 120 Hz, but has no
uncapped mode. In **Settings > Advanced**, enable **Show features for web
developers**. Under **Develop > Feature Flags**, turn off **Prefer Page
Rendering Updates near 60fps** and restart Safari.

---

Have a question not answered here? Ask on [Discord](https://discord.gg/GAXdbZCNGT) or [open an issue on GitHub](https://github.com/outfox/2dog/issues).
