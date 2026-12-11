---
title: Spaced Project Names
description: "Whitespace in the game project's .NET name makes dotnet publish silently drop its NuGet dependencies from 2dog hosts - an upstream .NET SDK bug 2dog guards against."
tagline: "Learn why spaces in project names break publishing, and how to avoid it."
---

# Project Names With Spaces Break Publish

An upstream .NET SDK bug causes `dotnet publish` to silently drop a *referenced* project's NuGet packages when that project's name (`PackageId`, `AssemblyName`, or `.csproj` filename) contains a space. Every 2dog web publish hits this.

The publish output includes the game's DLL, but omits its NuGet dependencies from `_framework`, causing a startup crash:

```text
System.IO.FileNotFoundException: Could not load file or assembly
'Newtonsoft.Json, Version=13.0.0.0, ...'
```

Godot often generates spaced names (for example, `Fast Dragon.csproj` for "Fast Dragon"). Stock Godot exports avoid the bug because the game is published as the *root* project, whereas 2dog hosts reference the game project.

## What 2dog Does

- `dnx 2dog add` refuses to scaffold hosts for a spaced .NET name and offers to rename it interactively or via `dnx 2dog add --rename NewName`. Only the .NET identity changes (the `.csproj` filename, `[dotnet] project/assembly_name` in `project.godot`, and the solution reference); Godot's display name (`config/name`) keeps its spaces.
- `dnx 2dog new` strips spaces automatically and prints a notice.

## Fixing an Affected Project by Hand

1. Close the Godot editor.
2. Rename `Fast Dragon.csproj` to `FastDragon.csproj`.
3. Set `project/assembly_name="FastDragon"` under `[dotnet]` in `project.godot`.
4. Update the `.csproj` path in your solution file.
5. In each host `.csproj`, update the `ProjectReference`, `TrimmerRootAssembly`, and `RootNamespace` entries using the old name.

Alternatively, duplicate the game's `PackageReference`s directly in the host `.csproj` (the SDK does not drop direct references), though renaming is easier to maintain.
