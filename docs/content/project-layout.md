---
title: Project Layout
description: "The recommended 2dog layout: the directory that contains project.godot is the .NET solution root, and small host projects for desktop, browser, and tests sit in folders that Godot ignores."
tagline: "Learn how to keep your game, hosts and tests in one tidy solution."
---

# Project Layout

In the recommended 2dog layout, the folder containing `project.godot` is your .NET solution root. Hosts and published artifacts sit in `.gdignore` subfolders, so your Godot project stays intact while your solution builds everything together.

## A typical 2dog / Godot project

<ConceptDiagram name="layout" />

![Illus. Moritz Voss: a white anthro dog in a hacker hoodie and their blue robot dog checking a trail map](img/2dog-trail-map.png)
*"So this is where everything is. Easy!"*

## Stays 100% Godot compatible

`MyGame.csproj` remains the single Godot C# project for scripts, source generators, `Godot.NET.Sdk`, and browser bootstrap code. Open `MyGame/` in the Godot :godot-version: .NET editor as usual – `.gdignore` keeps every host folder and `dist/` invisible to the editor, importer, and exporter.

Each host sits one level below `project.godot` with `<GodotProjectDir>..</GodotProjectDir>`, which embeds the project path for runtime lookup and [automatic resource import](/import-tool). `MyGame.csproj` excludes host subdirectories from its default compile globs so game and host code never cross-compile.

::: info Published output in `dist/`
Published builds write to `dist/` (hidden from Godot via `dist/.gdignore`). Desktop [publish profiles](/configuration#publish-profiles) (`win-x64`, `linux-x64`, `osx-arm64`, `win-x64-msix` in `MyGame.2dog/Properties/PublishProfiles/`, also shown in Visual Studio's Publish dialog) clean and write to `dist/MyGame.2dog/<platform>/`; web publishes write static sites to `dist/MyGame.web/`.
:::

## Run & Publish

Every host is a standard .NET project in `MyGame.slnx` (see [Hosts](/hosts/) for all host types):

| Task | Command | Output |
|------|---------|--------|
| Run desktop host | `dotnet run --project MyGame.2dog` | Interactive window |
| Run all tests | `dotnet test` (or `dotnet test --project MyGame.xunit`) | MTP test results |
| Publish desktop profile | `dotnet publish MyGame.2dog -p:PublishProfile=win-x64` | `dist/MyGame.2dog/win-x64/` |
| Publish web build | `dotnet publish MyGame.web` | `dist/MyGame.web/` |

## Generating This Layout

```bash
cd path/to/MyGame && dnx 2dog add   # add hosts around an existing Godot project
dnx 2dog new MyGame                 # create a new game and hosts together
```

See [`dnx 2dog add`](/cli/add), [`dnx 2dog new`](/cli/new), and the [CLI reference](/dnx-2dog) for all host and build options.

## Custom Layouts

An existing .NET app can host a Godot project from any relative or configured `GodotProjectDir`. Prefer the standard layout unless your repository structure needs them separated.
