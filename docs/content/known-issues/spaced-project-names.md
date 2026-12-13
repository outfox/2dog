---
title: Spaced Project Names
description: "Spaces in a .NET project name can cause dotnet publish to omit NuGet dependencies."
tagline: "Rename the project and keep the title players see."
---

# Project Names With Spaces Break Publish

If `2dog add` stops because the game project name contains spaces, rename
the .NET project before adding hosts. Your game can still appear as
"Fast Dragon" in Godot.

## Rename the .NET project {#what-2dog-does}

Close Godot and run this command in the game directory if you haven't
added any hosts yet.

```bash
dnx 2dog add --rename FastDragon
```

The tool renames `Fast Dragon.csproj` to `FastDragon.csproj` and updates the
solution and `project/assembly_name` in `project.godot`. It leaves the
display name (`config/name`) alone. For new games, `dnx 2dog new` drops the
spaces automatically.

## Why the game builds but fails after publishing

If the game DLL is present but one of its dependencies is missing from
`_framework`, you may see this at startup.

```text
System.IO.FileNotFoundException: Could not load file or assembly
'Newtonsoft.Json, Version=13.0.0.0, ...'
```

A .NET SDK bug can leave out a referenced project's NuGet dependencies
when its `PackageId`, `AssemblyName` or project filename contains whitespace.
A 2dog host references the game this way. Stock Godot publishes the game
as the root project, so the same project can export successfully there.

## Rename a project that already has hosts {#fixing-an-affected-project-by-hand}

1. Close the Godot editor.
2. Rename `Fast Dragon.csproj` to `FastDragon.csproj`.
3. Set `project/assembly_name="FastDragon"` under `[dotnet]` in `project.godot`.
4. Update the `.csproj` path in your solution file.
5. In each host's `.csproj`, replace the old name in `ProjectReference`,
   `TrimmerRootAssembly` and `RootNamespace` wherever it appears.
6. Publish the host again and check for the missing assembly.

If you can't rename the game, copy the affected `PackageReference`
entries into the host's `.csproj`. The SDK includes direct references.
You'll need to keep the versions in sync in both projects.
