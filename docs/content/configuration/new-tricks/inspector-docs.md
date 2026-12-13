---
title: C# Docs in the Inspector
description: "Show C# XML comments and [Description] attributes as tooltips in the Godot Inspector and as class reference pages in Search Help."
tagline: "Give your C# exports tooltips and help pages in the Godot editor."
keywords: "Godot C# export tooltip, Godot C# documentation, Godot inspector tooltip, Godot XML doc comments"
---

# C# Docs in the Inspector

In GDScript, you put a `##` comment above an `@export` variable and Godot
shows it as a tooltip in the Inspector. With 2dog, you can finally do the
same in C#. Hallelujah!

<img src="../../img/inspector-time-scale.png" data-screenshot alt="Godot Inspector showing the Time Scale tooltip for a C# property. Simulated seconds per real second. Moons move visibly at 60 and above.">

## Add a tooltip in C#

Put an XML summary above `[Export]`. Here's the property from the screenshot.

```csharp
/// <summary>
/// Simulated seconds per real second. Moons move visibly at 60 and above.
/// </summary>
[Export] public double TimeScale { get; set; } = 60.0;
```

Open your project in a 2dog [Editor host](/hosts/editor). The stock Godot
editor doesn't show these C# descriptions.

::: details Set up an Editor host
From your Godot project directory, add the host once. Replace `MyGame` in
the second command with your project's name.

```bash
dnx 2dog add --editor
dotnet run --project MyGame.editor
```

You can also run a [generic host](/hosts/generic) in editor mode with
`-c Editor -- --editor`.
:::

1. Click **Build** in the editor to pick up your changes.
2. Select the node that uses your script.
3. Hover over **Time Scale** in the Inspector to see the summary.

## Use a different description in the Inspector

Use the [Description attribute](https://learn.microsoft.com/dotnet/api/system.componentmodel.descriptionattribute)
to give scene designers a shorter tooltip while keeping the XML summary
for programmers. Add `using System.ComponentModel;` at the top of the file.

```csharp
/// <summary>Multiplier applied to the simulation time step.</summary>
[Export, Description("Simulated seconds per real second.")]
public double TimeScale { get; set; } = 60.0;
```

The Inspector and Search Help both show "Simulated seconds per real second."
in place of the summary. You can also use `[Description]` on its own.

::: details Use a custom tooltip attribute
If your project defines an attribute such as `[Tooltip("...")]`, give its
string parameter the name `tooltip` or `description`. 2dog checks constructor
parameters and named arguments, regardless of capitalization. It uses the
first nonempty string it finds under either name.
:::

## Find your script in Search Help

Press **F1** and type the script's file name without the extension. For
example, search for `Beacon` to find `"annotations/Beacon.cs"`.

Godot lists scripts by their quoted path unless you mark them with
`[GlobalClass]`. In that case, look for the class name instead.

Add a summary above the class declaration to introduce the script at the
top of its help page. Godot fills in the default values for exported
properties from the loaded script.

## Add detail to the help page

Use `<remarks>` to explain when a setting takes effect. For example, the
[Beacon script](https://github.com/outfox/2dog/tree/HEAD/demos/showcase/annotations/Beacon.cs)
ignores the frequency in steady mode.

```csharp
/// <summary>Pulses per second.</summary>
/// <remarks>Has no effect when Mode is set to Steady.</remarks>
[Export]
public float Frequency { get; set; } = 1.5f;
```

For a property, 2dog shows the remarks after the description, followed by
any `<value>` text. Both sections still appear when you use `[Description]`.

### Format text and link to other members

2dog converts these
[XML comments](https://learn.microsoft.com/dotnet/csharp/language-reference/xmldoc/recommended-tags)
to Godot's BBCode.

| To display | Write |
| --- | --- |
| Inline code | `<c>Steady</c>` |
| Code block | `<code>...</code>` |
| Paragraph | `<para>...</para>` |
| List | `<list><item>...</item></list>` |
| Member reference | `<see cref="Frequency"/>` |
| C# keyword | `<see langword="true"/>` |
| Web link | `<see href="https://2dog.dev/"/>` |

To put a link under **Online Tutorials**, add a `<seealso>` tag to the
class comment.

```csharp
/// <seealso href="https://2dog.dev/hosts/editor.html">Editor host</seealso>
```

### Document signals and enums

Describe when a signal fires in the delegate's summary. Use a `<param>` tag
for each argument so readers know what the signal sends.

```csharp
/// <summary>Emitted each time the light turns on.</summary>
/// <param name="count">Blinks since the node entered the tree.</param>
[Signal] public delegate void BlinkedEventHandler(int count);
```

You can add a summary above the enum itself and above each value. Godot
shows enums marked with `[Flags]` as bitfields, so readers can see which
values they can combine.

### Mark a member as deprecated or experimental

When you deprecate a property, point readers to its replacement.

```csharp
/// <deprecated>Use <see cref="Frequency"/> instead.</deprecated>
[Export] public float Interval { get; set; }
```

Use `<experimental>` to warn readers that a member may change. If you already
use the C# attributes `[Obsolete]` or `[Experimental]`, 2dog uses those in
preference to the corresponding XML tags.

## Try the showcase

From the root of the [2dog repository](https://github.com/outfox/2dog), run
the showcase editor.

```bash
dotnet run --project demos/showcase/showcase.editor
```

The editor opens with **Beacon** selected. Hover over **Frequency** to see
"Pulses per second." Press **F1** and search for `Beacon` to see the signal,
enum values and tutorial link alongside the property descriptions.

## If descriptions are missing

After editing a comment, click **Build** again. If the old text still appears,
check whether a description attribute overrides the summary.

If no C# descriptions appear, check that you opened the project through a
2dog host in editor mode. Build the game in `Debug` or `Editor`. Release builds
omit the documentation.

For projects with a custom `.csproj`, check that the game references
`2dog.godotsharp.editor` in those configurations. The 2dog templates include
this reference. It embeds the documentation in the game assembly, so you
don't need to enable `GenerateDocumentationFile` or rebuild the engine.
