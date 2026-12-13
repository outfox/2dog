---
title: Build Variants
description: "Choosing debug, release and editor variants with single or double precision."
tagline: "Learn how to pick debug, release or editor builds, in single or double precision."
keywords: "Godot double precision C#, 2dog build variants, TwoDogVariant, Godot editor variant"
---

# Build Variants

Use Debug while developing and Release when publishing. For desktop
tests or tools that call the Godot editor API, choose Editor. 2dog picks
the native engine build to match your .NET configuration.

| .NET configuration | `TwoDogVariant` | Use |
|--------------------|-----------------|-----|
| **Debug** | `debug` | Development, debugging, assertions, and tests |
| **Release** | `release` | Optimized production runtime |
| **Editor** | `editor` | `TOOLS_ENABLED`: editor APIs, import plugins, and `[Tool]` scripts |

## Selecting a variant

From a desktop host directory, choose the configuration on the command
line. You don't need extra packages for a different desktop variant.

```bash
dotnet run -c Debug
dotnet publish -c Release
```

For a test project that uses the editor API, run `dotnet test -c Editor`.

### Override the default

If a custom configuration needs the debug engine, set `TwoDogVariant`
in the host project. An explicit setting wins over the configuration.
Unrecognized configurations otherwise use `release`.

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <TwoDogVariant>debug</TwoDogVariant>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="2dog.engine" Version=":2dog-version:"/>
  </ItemGroup>
</Project>
```

Web hosts use `TwoDogWebVariant`. The `2dog.browser-wasm` package restores
both debug and release builds and requires both at build time.
Web, Android, iOS and mobile MAUI targets support Debug and Release.
They can't load the editor engine.

## Double precision

For large worlds, choose double precision across the game and its hosts.
You can still use the same build configurations.

::: warning Match your editor and extensions
Use a double-precision editor and rebuild your GDExtensions for double
precision. A mismatched extension can corrupt data because the engine
uses 64-bit components in vectors and other math types.
:::

For a new desktop project, select the precision when creating it.

```bash
dnx 2dog new MyGame --generic --double-precision
```

### Set up packages manually

Rebuild every project that uses Godot APIs against matching bindings.
Use these packages in place of their single-precision counterparts.

| Project | Double-precision package |
| --- | --- |
| Host | `2dog.engine.double` |
| Game and C# libraries using Godot | `2dog.godotsharp.double` |
| Editor API code | `2dog.godotsharp.editor.double` |
| GdUnit tests | `2dog.gdunit.double` |

The other UI, mobile, REPL and C# test integrations keep their regular
package names. 2dog selects native dependencies automatically. For a direct
native reference, append `.double` to the full name, for example
`2dog.win-x64.release.double`.

## Editor variants

To open the editor regularly, use the [Editor host](/hosts/editor). To
open it once from the generic host, select the Editor configuration and
pass `--editor` to Godot.

```bash
dotnet run --project MyGame.2dog -c Editor -- --editor
```

The configuration makes the editor API available. The flag opens the
editor and initializes singletons such as `EditorInterface`. A custom
host still needs to advance the main loop, even when no game scene is
active. See [C# Docs in the Inspector](/configuration/new-tricks/inspector-docs)
to add tooltips.

### Export from an editor host

Use the export dialog to edit presets. Run `dotnet publish` to build the
playable game. The embedded editor disables **Export Project**, **Export
All**, one-click deploy and the `--export-release` and `--export-debug`
commands.

[Resource import](/import-tool) runs separately during the build. You can
still export PCK, ZIP and patch files for [resource packs](/import-tool#pack-export).

## Experimental WebGPU

See [WebGPU](/configuration/new-tricks/webgpu) for driver support and
[Forward+ and Mobile on the web](/configuration/new-tricks/web-renderers)
for renderer selection and shader baking.
