---
title: Project Layout
description: "Keep your game and its .NET hosts in one solution beside project.godot."
tagline: "Find the files you edit in Godot and the projects you run in your IDE."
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
Replace `MyGame.2dog`, `MyGame.web` and `MyGame.xunit` with your host
folder names.

Desktop publish profiles clear `dist/MyGame.2dog/<platform>/` before
writing the new build. Keep your own files outside that folder.

| Task | Command |
| --- | --- |
| Open a desktop window | `dotnet run --project MyGame.2dog` |
| Run all tests | `dotnet test` |
| Run the xUnit project | `dotnet test --project MyGame.xunit` |
| Publish for Windows | `dotnet publish MyGame.2dog -p:PublishProfile=win-x64` |
| Publish a website | `dotnet publish MyGame.web` |

The website goes in `dist/MyGame.web/`. Edit the page in `MyGame.web/wwwroot/`
so your changes survive the next publish.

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
