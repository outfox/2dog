---
title: Project Layout
description: "The recommended 2dog layout: the directory that contains project.godot is the .NET solution root, and small host projects for desktop, browser, and tests sit in folders that Godot ignores."
tagline: "Learn how to keep your game, hosts and tests in one tidy solution."
---

# Project Layout

Open the folder containing `project.godot` in Godot and the `.slnx` file
in your .NET IDE. Keep scenes and game scripts in the game project.
Put code that starts the game on a particular platform in its [host](/hosts/).

## A typical 2dog project {#a-typical-2dog-godot-project}

<ConceptDiagram name="layout" />

![Illus. Moritz Voss: a white anthro dog in a hacker hoodie and their blue robot dog checking a trail map](img/2dog-trail-map.png)

## What Godot sees {#stays-100-godot-compatible}

`MyGame.csproj` holds your C# scripts and references `Godot.NET.Sdk`. The
game project also runs the source generators and includes the browser
startup code. It excludes host folders when compiling scripts.

Each host folder and `dist/` contains a `.gdignore` file. Godot skips these
directories when it scans, imports and exports your project. You can keep
working in the Godot :godot-version: .NET editor.

## Run and publish {#run-publish}

Run these commands from the solution root for the hosts you've added.

| Task | Command |
| --- | --- |
| Open a desktop window | `dotnet run --project MyGame.2dog` |
| Run all tests | `dotnet test` |
| Run the xUnit project | `dotnet test --project MyGame.xunit` |
| Publish for Windows | `dotnet publish MyGame.2dog -p:PublishProfile=win-x64` |
| Publish a website | `dotnet publish MyGame.web` |

The website goes in `dist/MyGame.web/`. Desktop profiles clean their target
folder before writing to `dist/MyGame.2dog/<platform>/`. Keep your own
files outside that folder.

Choose a [publish profile](/configuration#publish-profiles) in Visual Studio
or look in `MyGame.2dog/Properties/PublishProfiles/`. The desktop profiles
are `win-x64`, `linux-x64`, `osx-arm64` and `win-x64-msix`.

## Create this layout {#generating-this-layout}

For an existing game, run [`dnx 2dog add`](/cli/add) in the game folder.
For a new project, run [`dnx 2dog new MyGame`](/cli/new) in the parent folder.
Both commands let you [choose hosts](/dnx-2dog#host-flags).

## Custom layouts

If your app lives elsewhere in the repository, set `GodotProjectDir` in the
host project to the path to the folder containing `project.godot`. The
default is `..` because generated hosts sit one level below the game.
2dog uses this path to [import resources](/import-tool) and find the
project at runtime.
