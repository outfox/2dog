---
title: Resource Import
description: "How 2dog imports Godot resources and exports game packs during MSBuild: incremental imports driven by GodotProjectDir, the twodog.import helper, pack contents, and troubleshooting."
tagline: "Learn how 2dog imports your Godot resources while you build."
---

# Resource Import

Godot must import resources before a project can run – generating `.uid` files for C# scripts, processing assets, and populating `.godot/`. Without it, the engine reports missing UIDs. 2dog runs this import **automatically during MSBuild**.

## Automatic Import (MSBuild)

Any host project that sets `<GodotProjectDir>` and references `2dog.engine` runs an incremental import after `Build`:

- A shared stamp file in `<project>/.godot/` tracks input changes and skips up-to-date imports. Deleting `.godot/` forces a full reimport.
- Directories containing `.gdignore` (such as nested 2dog hosts) are excluded from change tracking.
- No installed Godot editor is required: `2dog.engine` launches a separate helper process (`twodog.import`) backed by the `editor`-variant `libgodot` (`2dog.<rid>.editor`), since `debug` and `release` natives cannot import. Only one import runs per project at a time.

### Properties

| Property | Default | Description |
|----------|---------|-------------|
| `TwoDogAutoImport` | `true` | Set `false` to disable automatic import. |
| `TwoDogRequireImport` | `false` | Set `true` to fail the build when no import helper or external editor is available (default: warn and skip). |
| `TwoDogForceImport` | `false` | Set `true` to force an import even when up to date (catches untracked changes such as deleted assets). |
| `TwoDogImportStampFile` | `<project>/.godot/2dog.import.stamp` | Override the stamp file path. |
| `TwoDogImportExcludes` | – | Semicolon-separated glob excludes in addition to `.gdignore` directories. |
| `GodotEditor` | – | Path to an external Godot editor binary used instead of `twodog.import` for imports and [pack exports](#pack-export). `GODOT_EDITOR` and `GODOT4` environment variables are ignored. |

## Pack Export

When you publish a host, the same helper exports the game's content using the host's export preset. The resulting pack contains **resources only** – the host publish already ships the game assembly, bindings, `libgodot`, and the .NET runtime, so 2dog skips Godot's built-in `dotnet publish` step.

- **Desktop:** packs sit beside the host executable, and the export copies the preset's GDExtension libraries next to them.
- **Web:** packs embed their GDExtension side modules.
- **External `GodotEditor`:** setting `<GodotEditor>` to a stock Godot binary delegates pack export to stock Godot, which runs Godot's own `.NET` publish against stock bindings (so 2dog-only engine APIs will not compile there) and does not copy GDExtension libraries into the host output.

Packs exported later – such as patches, DLC, or mods loaded via `ProjectSettings.LoadResourcePack` – are also resource-only. C# changes ship with host updates, and packs can only reference script classes already compiled into the host.

## Troubleshooting

### No import capability, or `GodotTools.dll` not found

MSBuild could not locate `2dog.<rid>.editor`, `twodog.import`, or `2dog.tools`. Restore `2dog.engine` (which brings in all three), or point `<GodotEditor>` at an external Godot editor binary.

### No `.uid` files generated

Check the build output for `TwoDog: Imported Godot project` and confirm the import ran with an `editor`-variant `libgodot` or external editor binary.
