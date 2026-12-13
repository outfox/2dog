---
title: Resource Import
description: "How 2dog imports Godot resources and exports game packs during MSBuild: incremental imports driven by GodotProjectDir, the twodog.import helper, pack contents, and troubleshooting."
tagline: "Learn how 2dog imports your Godot resources while you build."
---

# Resource Import

Build your host to import changed scenes, scripts and assets. You don't
need to open the Godot editor or run `godot --import` first.

```bash
dotnet build MyGame.2dog
```

After an import, look for `TwoDog: Imported Godot project` in the build
output. Godot writes imported assets to `.godot/` and creates `.uid` files
for C# scripts.

## Automatic import with MSBuild {#automatic-import-msbuild}

A host that references `2dog.engine` and sets `GodotProjectDir` checks for
changes after each build. Hosts share a timestamp file in `.godot/`.
If the inputs haven't changed, the next build skips the import.

If you deleted an asset or suspect the import is stale, force a new pass.

```bash
dotnet build MyGame.2dog -p:TwoDogForceImport=true
```

Folders containing `.gdignore` stay out of change tracking. This includes
the generated hosts. Removing the `.godot/` cache triggers a full reimport.

### Properties

Set these in the host's `.csproj`. On a build server, set
`TwoDogRequireImport` to `true` if missing import tools should fail the
build. The default is to warn and skip the import.

| Property | Default | Purpose |
| --- | --- | --- |
| `TwoDogAutoImport` | `true` | Import after building |
| `TwoDogRequireImport` | `false` | Fail if no importer is available |
| `TwoDogForceImport` | `false` | Ignore the timestamp check |
| `TwoDogImportStampFile` | `<project>/.godot/2dog.import.stamp` | Share import state between hosts |
| `TwoDogImportExcludes` | Empty | Skip additional paths using semicolon-separated globs |
| `GodotEditor` | Bundled helper | Use an external editor for imports and pack exports |

### Use an external editor

By default, 2dog runs `twodog.import` in a separate process with the
editor build of `libgodot`. Debug and release engines can't import.
Only one import runs per project at a time.

To use another editor, set `GodotEditor` to the path of its executable.
The importer ignores `GODOT_EDITOR` and `GODOT4`. This choice also affects
[pack export](#pack-export).

## Pack export

When you publish a host, the helper uses the host's export preset to pack
your resources. The .NET publish already includes your compiled game,
bindings, engine and runtime. The helper skips Godot's own .NET publish.

On desktop, the pack and the preset's GDExtension libraries go beside the
executable. Web packs include their GDExtension side modules.

### Update content after release

You can load a patch, mod or DLC pack with `ProjectSettings.LoadResourcePack`.
It can use script classes already compiled into the host. Ship a new host
build when you change C# code.

### Export with a stock editor

If `GodotEditor` points to a stock editor, Godot runs its own .NET publish
against stock bindings. Code that calls 2dog-specific engine APIs won't
compile there. The stock export also leaves GDExtension libraries out of
the host output.

## Troubleshooting

### No import capability, or `GodotTools.dll` not found

MSBuild could not locate `2dog.<rid>.editor`, `twodog.import`, or `2dog.tools`. Restore `2dog.engine` (which brings in all three), or point `<GodotEditor>` at an external Godot editor binary.

### No `.uid` files generated

Check the build output for `TwoDog: Imported Godot project` and confirm the import ran with an `editor`-variant `libgodot` or external editor binary.
