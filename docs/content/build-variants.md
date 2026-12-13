---
title: Build Variants
description: "Choosing debug, release and editor variants with single or double precision."
tagline: "Learn how to pick debug, release or editor builds, in single or double precision."
keywords: "Godot double precision C#, 2dog build variants, TwoDogVariant, Godot editor variant"
---

# Build Variants

2dog selects the native Godot variant from your .NET build configuration:

| .NET configuration | `TwoDogVariant` | Use |
|--------------------|-----------------|-----|
| **Debug** | `debug` | Development, debugging, assertions, and tests |
| **Release** | `release` | Optimized production runtime |
| **Editor** | `editor` | `TOOLS_ENABLED`: editor APIs, import plugins, and `[Tool]` scripts |

Every variant also comes in [double precision](#double-precision); `TwoDogVariant` stays the same.

## Selecting a Variant

`TwoDogVariant` defaults to `debug` in Debug, `editor` in Editor, and `release` in Release and other configurations. Override it explicitly in your host `.csproj` when needed:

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

Desktop platform meta-packages include all three variants, so no extra package references are required. Without an explicit override, select the variant through the build configuration:

```bash
dotnet run -c Debug
dotnet publish -c Release
dotnet test -c Editor
```

Web hosts use `TwoDogWebVariant` with the same configuration mapping (`2dog.browser-wasm` restores both `debug` and `release` natives; missing payloads fail the build). Web, Android, iOS, and mobile MAUI targets do not support the `editor` variant – use `Debug` or `Release`, or explicitly set a supported variant.

See [Configuration](/configuration) for full property and package details.

## Double Precision

Reference `2dog.engine.double` in the host and `2dog.godotsharp.double` in every game or library using Godot APIs (plus `2dog.godotsharp.editor.double` for Editor builds). Rebuild all Godot-dependent projects against the matching bindings – single- and double-precision types cannot be mixed.

```xml
<PackageReference Include="2dog.engine.double" Version=":2dog-version:" />
```

Integration packages that do not expose precision-dependent ABIs keep their ordinary names: `2dog.avalonia`, `2dog.blazor`, `2dog.qt`, `2dog.xunit`, `2dog.nunit`, `2dog.repl`, `2dog.android`, `2dog.ios`, and `2dog.maui`. `2dog.gdunit` becomes `2dog.gdunit.double`. Native dependencies are selected automatically; if referenced explicitly, append `.double` to the full package ID (for example, `2dog.win-x64.release.double`).

::: danger GDExtensions + Double Precision
Use only GDExtensions compiled for the same precision as the engine. In double precision, vectors and other math types use 64-bit floats, so mismatched extensions corrupt data.
:::

## Editor Variants

The `editor` variant enables editor APIs in desktop hosts. To launch the interactive editor and initialize editor singletons such as `EditorInterface`, pass `--editor`:

```bash
dotnet run --project MyGame.2dog -c Editor -- --editor
```

The generic host passes its arguments to Godot unchanged, so it opens the editor only when you pass `--editor`, and its frame loop then pumps the editor's main loop. The [Editor host](/hosts/editor) always opens the editor and builds in the Editor configuration by default. Custom hosts must continue pumping the engine loop and must not assume a game scene is active in editor mode.

2dog editor hosts show the XML docs and `[Description]` attributes of C# exports as inspector tooltips; see [C# Docs in the Inspector](/configuration/new-tricks/inspector-docs).

Resource import runs separately at build time; see [Resource Import](/import-tool). The embedded editor's export dialog edits the presets used by `dotnet publish`, but cannot build playable executables directly – **Export Project**, **Export All**, one-click deploy, and `--export-release`/`--export-debug` are disabled inside a host. PCK/ZIP and patch exports remain available for resource-only packs; see [Pack export](/import-tool#pack-export).

## Experimental WebGPU

See [New Tricks: WebGPU](/configuration/new-tricks/webgpu) for supported targets, desktop and browser setup, fallback behavior, adapter/shader limits, and source builds. For web renderer selection and shader baking, see [Forward+ and Mobile on the web](/configuration/new-tricks/web-renderers).
