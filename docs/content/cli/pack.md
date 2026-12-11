---
title: 2dog pack
description: "Reference for 2dog pack: inspect exported .pck files and embedded packs without an engine or project."
tagline: "Learn how to peek inside your exported .pck files."
---

# `2dog pack`

Inspects Godot `.pck` bundles directly, without needing an engine or project. Also reads `.pck` data [embedded in an executable](/configuration#pack-inside-the-app).

```bash
2dog pack list <pck>
```

| Argument | Description |
|----------|-------------|
| `<pck>` | Path to a `.pck` file or an executable with an embedded `.pck` |

`list` prints the pack format version, Godot version, and every entry sorted largest first. Supports the [global and output options](/dnx-2dog#global-options) (pass `--json` for structured output).

## Examples

```bash
dnx 2dog pack list dist/MyGame.web/godot.pck
```

```text
dist/MyGame.web/godot.pck: pack format v4 (Godot 4.7), 19 file(s), 0.0 MiB content
      21,582  .godot/imported/icon.svg-218a8f2b3041327d8a5756f3a245f83b.ctex
      11,593  icon.svg
       7,602  .godot/exported/133200997/export-3070c538c03ee49b7677ff960a3f5195-main.scn
         656  project.binary
         316  spinning_cube.gdc
...
```
