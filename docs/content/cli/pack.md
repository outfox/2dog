---
title: 2dog pack
description: "List the files in an exported Godot pack or executable in order of size."
tagline: "Find the largest resources in your published game."
---

# `2dog pack`

Find the largest resources in an exported Godot game without opening
the project. Pass a `.pck` file or an
[executable containing the pack](/configuration#pack-inside-the-app).

## Inspect a web build {#examples}

After [publishing the Web host](/hosts/web), run this from your game
directory.

```bash
dnx 2dog pack list dist/MyGame.web/godot.pck
```

The first line gives the pack format and Godot version. Entries follow
in descending order of size. In this example, the imported texture takes
more space than its source SVG.

```text
dist/MyGame.web/godot.pck: pack format v4 (Godot 4.7), 19 file(s), 0.0 MiB content
      21,582  .godot/imported/icon.svg-218a8f2b3041327d8a5756f3a245f83b.ctex
      11,593  icon.svg
       7,602  .godot/exported/133200997/export-3070c538c03ee49b7677ff960a3f5195-main.scn
         656  project.binary
         316  spinning_cube.gdc
...
```

## Command syntax

```bash
2dog pack list <pck>
```

Replace `<pck>` with the path to the pack or executable. To process the
list in a script, use [`--json`](/dnx-2dog#output).
