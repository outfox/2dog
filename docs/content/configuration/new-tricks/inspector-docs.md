---
title: C# Docs in the Inspector
description: "Show the XML doc comments and [Description] attributes of C# exports as Godot inspector tooltips and Search Help pages, without rebuilding the engine."
tagline: "Learn how to give your C# exports tooltips and help pages in the Godot editor."
keywords: "Godot C# export tooltip, Godot C# documentation, Godot inspector tooltip, Godot XML doc comments"
---

# C# Docs in the Inspector

Godot's C# module generates no script documentation, so the stock editor shows
no descriptions for C# exports. In a 2dog editor host, hovering an exported field
or property shows its docs, and **Search Help** (F1) opens a class reference page
for each C# script, as for GDScript.

## Use It

Add an [Editor host](/hosts/editor) and run it from your Godot project directory:

```bash
dnx 2dog add --editor
dotnet run --project MyGame.editor
```

Then document your exports:

```csharp
using System.ComponentModel;
using Godot;

/// <summary>A light that pulses.</summary>
public partial class Beacon : OmniLight3D
{
    /// <summary>Glow radius, in meters.</summary>
    [Export] public float Radius { get; set; } = 2.5f;

    [Export, Description("Pulses per second.")]
    public float Frequency { get; set; } = 1.5f;
}
```

The game's `2dog.godotsharp.editor` reference, which 2dog templates add for Debug
and Editor builds, writes the docs into the game assembly; you need no
`GenerateDocumentationFile`. The editor host reads them when the editor loads the
game and again after each rebuild. Any 2dog host in editor mode shows them, such
as a [generic host](/hosts/generic) run with `-c Editor -- --editor`.

## Doc sources

- A member's description is the text of an attribute argument named
  `description` or `tooltip`, such as
  [`[Description]`](https://learn.microsoft.com/dotnet/api/system.componentmodel.descriptionattribute)
  or your own `[Tooltip("...")]`. Without one, it is the
  [XML doc comment](https://learn.microsoft.com/dotnet/csharp/language-reference/xmldoc/recommended-tags)'s
  `<summary>`. `<remarks>` and `<value>` follow.
- `<c>`, `<code>`, `<para>`, lists and `<see cref/href/langword>` become Godot
  BBCode; a class's `<seealso href>` links become **Online Tutorials**.
- `<deprecated>` and `<experimental>` tags, or `[Obsolete]` and `[Experimental]`,
  mark members as in GDScript.
- Enums (`[Flags]` as bitfields) and `[Signal]` delegates, with their `<param>`
  docs, are documented too. Defaults come from the loaded script.

Scripts without `[GlobalClass]` are listed by their quoted path, like GDScript
files: `"scripts/Player.cs"`.

## Try It

The showcase's
[`annotations/`](https://github.com/outfox/2dog/tree/HEAD/demos/showcase/annotations)
scripts use every doc source, and its `showcase.editor` host opens them:

```bash
dotnet run --project demos/showcase/showcase.editor
```

Hover the `Beacon` node's properties, or press F1 and search for `Beacon`.

## Keep in mind

- **2dog hosts only:** the stock Godot editor opens the same project without the
  docs. Nothing changes in the engine, so no native rebuild is involved.
- **Debug and Editor builds:** Release builds of the game carry no docs.
