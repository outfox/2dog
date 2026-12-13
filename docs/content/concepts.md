---
title: Core Concepts
description: "How 2dog inverts Godot ownership: your .NET host owns the process and drives embedded libgodot, with GodotSharp API access, the main loop, resource paths, and the single-instance rule."
tagline: "An overview of the concepts behind 2dog, Godot in .NET."
---

# Core Concepts

Teaching an old robot new tricks – without making it forget any of the old ones.

2dog adds small "sidecar" .NET projects called [Hosts](/hosts/) alongside your Godot project. Each host embeds Godot via `libgodot` (introduced in Godot 4.6) so your .NET code can run before, alongside, or after the engine.

![Illus. Moritz Voss: a white anthro dog in a hacker hoodie and glasses scouting ahead with their blue Godot robot dog](img/2dog-scouting.png)
*"It's a companion, not a replacement."*

Your Godot project stays unchanged. Keep editing scenes, GDScript, and C# in the official Godot editor as usual.

## 2dog is Godot, backwards

In a stock Godot app, Godot owns the process and loads .NET inside it. 2dog flips ownership: your .NET host owns startup, frames, and shutdown, treating Godot as a rendering, physics, and audio library.

<ConceptDiagram name="inversion" />

Because your .NET process is in charge, you can run your game as a desktop app, a browser WebAssembly site, a mobile app, a control inside Avalonia/WinUI/Qt/MAUI, or a headless xUnit/NUnit test suite – all from the same Godot project.

## Many, many hosts {#one-project-many-hosts}

Hosts sit in `.gdignore` subfolders next to `project.godot` so the Godot editor ignores them while your `.slnx` solution builds everything together. Each host references your existing `MyGame.csproj` and pulls `2dog.engine` plus platform-specific `libgodot` binaries from NuGet.

<ConceptDiagram name="hosts" />

- **At dev time**, hosts read scenes and scripts directly from `GodotProjectDir` (`..`), and MSBuild auto-imports changed resources before running ([Resource Import](/import-tool)).
- **On `dotnet publish`**, .NET ships your compiled assemblies and `libgodot`, while 2dog packs your Godot resources into a `.pck` alongside (or inside) the app.

See [Project Layout](/project-layout) for the exact folder structure.

## `libgodot`, NuGet packages, and build variants

2dog ships prebuilt `libgodot` binaries as NuGet packages (`2dog.*` on NuGet; `twodog.*` in C# namespaces) built from a small [Godot fork](/godot-forks). The fork adds clean engine restart and lets an existing .NET runtime host Godot rather than Godot bootstrapping .NET.

`2dog.engine` selects the native `libgodot` variant matching your build configuration – `debug`, `release`, or `editor` – automatically. See [Build Variants](/build-variants) for details, including double precision.

## GodotSharp (plus GDScript and GDExtensions)

Once the engine starts, the full official GodotSharp C# API works as usual, alongside any GDScript and GDExtensions in your project:

```csharp
using var engine = new Engine("MyGame", args: args);
GodotInstance godot = engine.Start();

SceneTree tree = engine.Tree;
var scene = GD.Load<PackedScene>("res://my_scene.tscn");
tree.Root.AddChild(scene.Instantiate());
```

Wondering how 2dog relates to Godot's upcoming `godot-dotnet` bindings? See the [FAQ](/faq).

## Your main loop and engine lifecycle

Instead of Godot hiding the main loop, each host steps the engine frame by frame:

```csharp
while (engine.Update())
{
    // Godot runs physics, rendering, input, and your scripts here.
    if (shouldQuit)
        break;
}
```

<ConceptDiagram name="lifecycle" />

`Engine` owns the running instance. `Update()` returns `false` once Godot wants to quit (for example when the window closes), and `RequestQuit()` asks Godot to stop. When teardown finishes, `Exited` fires and `Completion` completes on every platform – synchronously on desktop (`Dispose`), asynchronously in the browser (`DisposeAsync`).

Only one `Engine` instance can be active in a process at a time, though you can shut it down and start another sequentially. See [Single Godot Instance](/known-issues/single-instance) and the [Engine API](/api/engine) for lifecycle details.

