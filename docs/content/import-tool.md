---
title: Resource Import
description: "A 2dog host imports changed Godot resources at build time and packs them when you publish."
tagline: "Reimport assets from the command line or use your own Godot editor."
---

# Resource Import

After adding a texture or editing a script, build your host from the
folder containing `project.godot`. The build imports changed resources
even when the Godot editor is closed.

```bash
dotnet build MyGame.2dog
```

After an import, look for `TwoDog: Imported Godot project` in the build
output. Godot writes imported assets to `.godot/` and creates `.uid` files
for C# scripts.

## Automatic import with MSBuild {#automatic-import-msbuild}

A host that references `2dog.engine` and sets `GodotProjectDir` checks for
changes after each build. Hosts share an input list and timestamp in
`.godot/`. Adding, editing or deleting a resource triggers another import.
If the inputs haven't changed, the next build skips the import.

If you suspect the import is stale, force a new pass.

```bash
dotnet build MyGame.2dog -p:TwoDogForceImport=true
```

### Which files count as inputs?

Import and export track raw files, custom importers, shaders and editable
`.import` settings. Only export tracks the `.uid` files Godot generates.
Both skip folders containing `.gdignore` and their descendants, including
the generated hosts. Removing the `.godot/` cache triggers a full reimport.

2dog skips hidden directories (including `.git`, `.godot` and `.packages`),
nested Godot projects, directory links, configured NuGet caches, build and
publish paths, and the project's `dist/` folder. It recognizes .NET output
trees by files such as `obj/project.assets.json`. An asset folder named
`art/obj/` or `packages/` can still contain game resources.

An export preset's `include_filter` can select hidden files. For example,
`*.raw` makes changes to `.license.raw` trigger an export without an import.
Use `TwoDogImportExcludes` to skip additional inputs on all platforms.

If an export plugin reads a file outside the scan, add the dependency to
the host. This tells MSBuild when to export again. The preset and plugins
still determine which files go in the pack.

```xml
<PropertyGroup>
  <TwoDogImportExcludes>$(MSBuildProjectDirectory)/../scratch/**</TwoDogImportExcludes>
</PropertyGroup>
<ItemGroup>
  <TwoDogDesktopExportInputs Include="../generated/catalog.dat" />
</ItemGroup>
```

For Android, iOS and Web, use `TwoDogAndroidExportInputs`,
`TwoDogIosExportInputs` and `TwoDogWebExportInputs` respectively.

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

Desktop builds keep the pack and the preset's GDExtension libraries under
`$(IntermediateOutputPath)twodog-pack/`. This keeps Release and Debug packs
separate when they share a publish folder.

With the default `TwoDogEmbedPack=false`, each folder publish copies the
pack and libraries beside the executable, even when it reuses a previous
export. With [`TwoDogEmbedPack=true`](/configuration#pack-inside-the-app),
2dog puts the pack inside the executable on Windows and Linux or in
`Contents/Resources` inside the macOS app bundle.

Web packs include their GDExtension side modules.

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

Run `dotnet restore MyGame.2dog` to restore `2dog.engine` and its import
tools. If the message persists, check the restore log for
`2dog.<rid>.editor`, `twodog.import` and `2dog.tools`. You can also
[use an external editor](#use-an-external-editor).

### No `.uid` files generated

[Force an import](#automatic-import-msbuild) and look for
`TwoDog: Imported Godot project` in the build output. If the message is
missing, check that the host sets `GodotProjectDir` and that
`TwoDogAutoImport` is enabled. Import requires the editor build of
`libgodot` or an external Godot editor.
