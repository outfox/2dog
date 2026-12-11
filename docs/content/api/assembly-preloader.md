---
title: twodog.fixture.AssemblyPreloader
description: "API reference for AssemblyPreloader, which preloads game assemblies into the default AssemblyLoadContext before Godot starts."
tagline: "Learn how to load your game assemblies before Godot starts."
---

# `twodog.fixture.AssemblyPreloader`

Preloads game assemblies into the default `AssemblyLoadContext` before Godot
starts.

```csharp
public static class AssemblyPreloader
```

**Package:** `2dog.engine`  
**Namespace:** `twodog.fixture`

::: info Advanced API
`FixtureBase` calls this automatically. Use it only in a custom host that
references game types directly without `FixtureBase`.
:::

## `PreloadGameAssemblies`

```csharp
public static void PreloadGameAssemblies(string projectPath)
```

Loads compiled game assemblies from `.godot/mono/temp/bin/{Configuration}` into
the default context so Godot's plugin context does not load a second copy with a
different type identity.

When the host references the game project, the preloader loads the host's own
build output and skips other configurations or stale renamed assemblies.
Otherwise it loads the first non-empty folder in `Debug`, `Release`, `Editor`
order.

| Parameter     | Description                          |
|---------------|--------------------------------------|
| `projectPath` | Directory containing `project.godot` |

Call before `Engine.Start()`. No-op in the browser. Discovery and load failures
are logged to the console rather than thrown, and one failed assembly does not
skip the rest.

```csharp
var projectDir = twodog.Engine.ResolveProjectDir();
AssemblyPreloader.PreloadGameAssemblies(projectDir);

using var engine = new twodog.Engine("MyGame", projectDir, "--headless");
engine.Start();
```
