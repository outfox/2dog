---
title: GdUnit Configuration
description: "Configure GdUnit host packages, private resource roots, execution limits, and artifacts."
tagline: "Choose where GdUnit looks for tests and writes its logs."
---

# GdUnit Configuration

Use `dnx 2dog add --gdunit` to create a [GdUnit host](/hosts/gdunit).
Keep the empty `.gdignore` file in `MyGame.gdunit/` so Godot skips the
test resources when you open the game.

The host imports a private copy for each run. It runs headlessly and
disables the normal game import and pack export. The `2dog.gdunit`
package includes GdUnit and the tools needed for the import.
For double precision, choose `2dog.gdunit.double`.

## Select the runner

Run `dotnet test --project MyGame.gdunit` from the game directory.
If the root [`global.json`](/testing/#test-runners) doesn't select
Microsoft.Testing.Platform, run `dotnet test` inside `MyGame.gdunit/`.

The generated local `global.json` selects Microsoft.Testing.Platform and
the .NET 10 SDK with `rollForward` set to `latestFeature`.

## Execution options

Edit `GdUnitOptions` in `MyGame.gdunit/Program.cs`. The generated host
sets `TestRoots` to `["MyGame.gdunit/tests"]`. If your suites live in
`tests/` beside `project.godot`, use `["tests"]` instead.

| Property | Default | Purpose |
| --- | --- | --- |
| `ProjectPath` | Required | Directory containing `project.godot` |
| `TestRoots` | `tests` | Test directories relative to the game |
| `ArtifactsDirectory` | Host output `TestResults/gdunit` | Parent directory for staged projects and logs |
| `ProjectAssemblyDirectory` | Host output | Directory holding built game assemblies and dependencies |
| `ImportTimeout` | 2 minutes | Timeout for the separate import process (must be positive) |
| `SessionTimeout` | 5 minutes | Timeout for one embedded session (must be positive) |

For tests inside a host, include the folder in the path, for example
`MyGame.gdunit/tests`. Test roots must be inside the game. They can sit
under a `.gdignore` folder, but nested ignored folders remain excluded.

The private copy contains the targets of file symlinks. Directory symlinks
aren't supported.

## Artifacts

Open the newest folder under `ArtifactsDirectory` to inspect the last
run. Listing tests also creates a folder, so check the timestamp.

| Artifact | Contents |
| --- | --- |
| `project/` | Writable staged game copy, selected tests, pinned GdUnit runtime, and bridge |
| `import.log` | Resource import helper output |
| `godot.log` | Embedded engine native log |
| `events.json` | Serialized discovery, lifecycle, and result events |

For session hook reports, look in `project/twodog_test_host/reports/`.
On Windows, keep `ArtifactsDirectory` short to avoid path length errors.

## Manual setup

If you're adding tests to an existing .NET project by hand, use this
project file as a starting point.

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

For games with C# code, add a `ProjectReference` to `../MyGame.csproj`.
Exclude `MyGame.gdunit/**` from the game's C# compilation.

In `Program.cs`, create the builder with `TestApplication.CreateBuilderAsync`.
Import the namespace named by `RootNamespace` for the generated extension
methods. After resolving the game directory as `project`, register the
extensions and your test folder.

```csharp
builder.AddSelfRegisteredExtensions(args);
builder.AddGdUnit(new GdUnitOptions
{
    ProjectPath = project,
    TestRoots = ["MyGame.gdunit/tests"]
});
```

See [global settings](/configuration#properties) for the game directory
and engine variant. See [Testing with GdUnit](/testing/gdunit) to select
individual tests.
