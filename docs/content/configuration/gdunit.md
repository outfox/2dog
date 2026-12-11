---
title: GdUnit Configuration
description: "Configure GdUnit host packages, private resource roots, execution limits, and artifacts."
tagline: "Learn how to configure GdUnit runs, limits and test artifacts."
---

# GdUnit Configuration

Set properties in `MyGame.gdunit/MyGame.gdunit.csproj`, which references `2dog.gdunit` (or `2dog.gdunit.double` for double precision). The package bundles a pinned official GdUnit runtime plus the engine and editor-tool dependencies needed for private imports – no separate GdUnit addon is required.

[Global settings](/configuration#properties) control `GodotProjectDir`, analyzers, and [native variant](/build-variants) (`Debug`, `Release`, or `Editor`). The host always runs headlessly and disables standard game import and pack export because each run imports its own private stage. Keep an empty `.gdignore` in `MyGame.gdunit/` so the game ignores test resources.

## Manual setup

For manual setup without `2dog add --gdunit`, create `MyGame.gdunit/MyGame.gdunit.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <RootNamespace>MyGame.GdUnit</RootNamespace>
    <GodotProjectDir>..</GodotProjectDir>
    <TwoDogRemoveDuplicateGodotAnalyzers>true</TwoDogRemoveDuplicateGodotAnalyzers>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="2dog.gdunit" Version="$(TwoDogVersion)" />
    <PackageReference Include="Microsoft.Testing.Extensions.CodeCoverage" Version="18.*" />
    <AssemblyMetadata Include="GodotProject" Value="$(MSBuildProjectDirectory)/.." />
  </ItemGroup>
</Project>
```

For C# or mixed games, add a `<ProjectReference Include="../MyGame.csproj" />` and exclude `MyGame.gdunit/**` from the game's compile glob. Wire `Program.cs` with `TestApplication.CreateBuilderAsync`, `builder.AddSelfRegisteredExtensions(args)` (generated in `RootNamespace`), and `builder.AddGdUnit(new GdUnitOptions { ProjectPath = project, TestRoots = ["MyGame.gdunit/tests"] })`.

## Select the runner

The host uses Microsoft.Testing.Platform (MTP) on .NET 10. See [Test runners](/testing/#test-runners) for root `global.json` setup; generated hosts also include a local `MyGame.gdunit/global.json` pinning SDK `10.0.100` (`rollForward: latestFeature`) and `"test": { "runner": "Microsoft.Testing.Platform" }`. Run `dotnet test MyGame.gdunit` from the project root, or from `MyGame.gdunit/` if your root `global.json` does not select MTP.

## Execution options

Configure `GdUnitOptions` in `Program.cs`:

| Property | Default | Purpose |
| --- | --- | --- |
| `ProjectPath` | Required | Directory containing `project.godot` |
| `TestRoots` | `tests` | Test directories relative to the game |
| `ArtifactsDirectory` | Host output `TestResults/gdunit` | Parent directory for staged projects and logs |
| `ProjectAssemblyDirectory` | Host output | Directory holding built game assemblies and dependencies |
| `ImportTimeout` | 2 minutes | Timeout for the separate import process (must be positive) |
| `SessionTimeout` | 5 minutes | Timeout for one embedded session (must be positive) |

Include nested host folders in `TestRoots` (e.g. `MyGame.gdunit/tests`). Roots must stay inside the source game and may live under a `.gdignore` folder; nested `.gdignore` trees inside a root stay excluded. Symlinked files stage as copies of their targets; symlinked directories are unsupported.

## Artifacts

Each request writes to a fresh subdirectory under `ArtifactsDirectory` and retains it for inspection:

| Artifact | Contents |
| --- | --- |
| `project/` | Writable staged game copy, selected tests, pinned GdUnit runtime, and bridge |
| `import.log` | Resource import helper output |
| `godot.log` | Embedded engine native log |
| `events.json` | Serialized discovery, lifecycle, and result events |

GdUnit session-hook reports live under `project/twodog_test_host/reports/`. On Windows, keep `ArtifactsDirectory` short for deeply nested repos to avoid path-length failures.

See the [GdUnit host guide](/hosts/gdunit) for scaffolding and [Testing with GdUnit](/testing/gdunit) for execution and filtering behavior.
