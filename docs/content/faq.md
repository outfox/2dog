---
title: FAQ
description: "Frequently asked questions about 2dog: how it differs from godot-dotnet, GodotSharp compatibility, separate tool and engine packages, and frame rate caps in the browser."
tagline: "Curious about 2dog? Find quick answers to the most common questions."
---

# FAQ

## How does 2dog relate to GodotSharp and `godot-dotnet`?

They solve different problems:

- **[`godot-dotnet`](https://github.com/godotengine/godot-dotnet)** embeds .NET in Godot via a new bindings layer for native extensions.
- **2dog** embeds Godot in .NET: your application owns the process and loads `libgodot` as a library.

2dog is **not** a replacement for GodotSharp – it embeds GodotSharp and Godot's C# source generators, so `GD`, `Node`, `[Export]`, and signals work as usual. Only process ownership changes:

```text
Classic Godot (godot-mono)          2dog
godot-mono  <- drives engine        your .NET app  <- drives engine
├── GodotSharp (your code)          └── libgodot
└── GDExtensions                        ├── GodotSharp (your code)
                                        └── GDExtensions
```

Use `godot-dotnet` for writing native GDExtensions in .NET. Use 2dog to host Godot inside a .NET app or UI, export C# games to the browser, or run tests with `dotnet test`. 2dog plans to adopt `godot-dotnet` once it reaches practical feature parity with GodotSharp.

## Why is the library (`2dog.engine`) separate from `2dog`?

NuGet does not allow a .NET tool package to also be referenced as a `PackageReference` ([`NU1213`](https://learn.microsoft.com/nuget/reference/errors-and-warnings/nu1213)). Therefore `2dog` is the CLI tool, `2dog.engine` is the runtime library, and `2dog.templates` provides the `dotnet new` templates. All three ship in lockstep and produce identical host output; see [`dnx 2dog add`](/cli/add).

## Why does the browser build never exceed my display's refresh rate?

Browser hosts drive Godot's frame loop via `requestAnimationFrame`, which runs once per display refresh. Godot's vsync setting has no effect on the web, and `application/run/max_fps` can only lower the cap.

::: tip Uncapped browser benchmarking
To measure uncapped FPS (restore defaults afterward to avoid high power draw):
- **Chrome / Edge:** launch with `--disable-frame-rate-limit --disable-gpu-vsync` (close existing windows first or pass `--user-data-dir=/tmp/2dog-bench`).
- **Firefox:** set `layout.frame_rate` to `0` in `about:config` (`-1` restores vsync).
- **Safari:** enable **Settings → Advanced → Show features for web developers**, then disable **Develop → Feature Flags → Prefer Page Rendering Updates near 60fps** and restart (raises the cap to display refresh, such as 120 Hz; no uncapped mode exists).
:::

---

Have a question not answered here? Ask on [Discord](https://discord.gg/GAXdbZCNGT) or [open an issue on GitHub](https://github.com/outfox/2dog/issues).
