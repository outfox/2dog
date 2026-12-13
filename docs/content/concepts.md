---
title: Core Concepts
description: "A 2dog host is a .NET app that starts Godot and controls the game loop."
tagline: "See how a desktop app and a test can run the same Godot project."
---

# Core Concepts

A [host](/hosts/) is a .NET application that starts Godot and runs your game.
For example, you can have one host for a desktop window and another for
your tests. Both use the scenes and scripts you edit in Godot.

![Illus. Moritz Voss: a white anthro dog in a hacker hoodie and glasses scouting ahead with their blue Godot robot dog](img/2dog-scouting.png)

## Who starts the game? {#2dog-is-godot-backwards}

When you press **Play** in the official editor, Godot starts the game and
loads .NET for your C# scripts. In a 2dog host, your .NET app starts first.
It loads Godot as a library called `libgodot` and decides when to run
each frame and when to quit.

<ConceptDiagram id="startup" name="inversion" />

This lets you run code before Godot starts, display a game inside a desktop
app, or start a scene in a test and inspect it after a few frames.

## One project, many hosts {#one-project-many-hosts}

Add a host for each way you want to run the game. A browser build, a mobile
app and a headless test suite can share a single game project.

<ConceptDiagram name="hosts" />

Each host has its own folder next to `project.godot`. A `.gdignore` file
keeps it out of the Godot editor. Your IDE sees all the projects in
[the same solution](/project-layout).

During development, the host reads resources from your game directory.
MSBuild [imports changed assets](/import-tool) before the game runs.
When you publish, 2dog packs the resources into a `.pck` file. The app
ships with that pack, your compiled code and `libgodot`.

## Use Godot from C# {#godotsharp-plus-gdscript-and-gdextensions}

Your C# scripts still use GodotSharp. GDScript and GDExtensions can run
alongside them. A host can also use Godot's API directly after `Start()`.
For example, you can add a second scene to a running game.

In the [generic host](/hosts/generic), find `engine.Start()` in `Program.cs`.
Add the last two lines of this example after that call. Replace
`res://my_scene.tscn` with the path to the extra scene.

```csharp
using var engine = new twodog.Engine("MyGame", args: args);
engine.Start();

using var extraScene = Godot.GD.Load<Godot.PackedScene>("res://my_scene.tscn");
engine.Tree.Root.AddChild(extraScene.Instantiate());
```

When you run the host, the new scene joins the tree alongside your main
scene. To check the result, call `engine.Tree.Root.PrintTree()` after
`AddChild` and look for both nodes in the terminal.

## Run the game loop {#your-main-loop-and-engine-lifecycle}

The generic host already has a loop that calls `Update()` once per
frame. In your own desktop app, put this loop after the startup code.
Closing the game window makes `Update()` return `false`.

```csharp
while (engine.Update())
{
    // Run your own per-frame code here.
}
```

<ConceptDiagram name="lifecycle" />

Call `RequestQuit()` to ask Godot to stop. On desktop, `using` disposes
the engine at the end of the scope. In the browser, await `DisposeAsync()`.
Once shutdown finishes, the engine raises `Exited` and completes the
`Completion` task.

Wait for shutdown before starting another engine in the same .NET load
context. See [Restarting Godot](/known-issues/single-instance) and the
[Engine API](/api/engine).

## Where the engine comes from {#libgodot-nuget-packages-and-build-variants}

Your host references the `2dog.engine` NuGet package. It selects a
[build variant](/build-variants) for your platform and configuration.
You use `2dog` in package names and `twodog` in C# namespaces.

The binaries come from [2dog's Godot fork](/godot-forks), which allows
Godot to use an existing .NET runtime and restart in the same process.
See the [FAQ](/faq) for how 2dog relates to `godot-dotnet`.
