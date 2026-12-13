---
title: twodog.fixture.AssemblyPreloader
description: "API reference for AssemblyPreloader, which preloads game assemblies into the default AssemblyLoadContext before Godot starts."
tagline: "Learn how to load your game assemblies before Godot starts."
---

# `twodog.fixture.AssemblyPreloader`

If your custom host uses a C# game class directly, load the game assembly
before you start Godot. This keeps the host and Godot from treating two
copies of the same class as different types.

[`FixtureBase`](/api/fixture-base#fixturebase) does this for you. In a
custom desktop host without a fixture, use `AssemblyPreloader` from the
`2dog.engine` package.

```csharp
using twodog.fixture;

var projectDir = twodog.Engine.ResolveProjectDir();
AssemblyPreloader.PreloadGameAssemblies(projectDir);

using var engine = new twodog.Engine("MyGame", projectDir, "--headless");
engine.Start();
```

## `PreloadGameAssemblies`

```csharp
public static void PreloadGameAssemblies(string projectPath)
```

Pass the directory containing `project.godot`. Assemblies load into the
default `AssemblyLoadContext`. In the browser the call has no effect.

### Which build does it load?

If the host references the game project, the preloader uses the host's
own build output. It skips other configurations and stale assemblies from
before a rename.

Otherwise it looks under `.godot/mono/temp/bin/` and chooses the first
nonempty directory in this order: `Debug`, `Release`, then `Editor`.

Check the console for discovery or load errors. A failed assembly doesn't
stop the preloader from trying the others.
