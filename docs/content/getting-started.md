---
title: Getting Started
description: "Run Godot inside .NET applications with desktop, web, and test hosts."
tagline: "Take Godot for a walk! Learn how to run your game in .NET in minutes."
keywords: "embed Godot in .NET, Godot C# web export"
---

# Let's take Godot for a walk!

**2dog** embeds **Godot** inside **.NET** applications. Build games, apps, and
tools for **desktop**, **web**, and **mobile**, integrate with **UI** frameworks
and **web servers**, and run **tests** right in your IDE.

![Illus. Diego Rago: a white anthro dog in a hacker hoodie and glasses walking their blue Godot robot dog](img/2dog-walkies-big.png)
*(illustration by [Diego Rago](https://diegorago.com) - Dogbot and Lucky!)*

## Finally, Godot C# on the web! {#from-stock-godot-to-the-browser}

::: tip Prerequisites: the [.NET 10 SDK](https://dotnet.microsoft.com/download) and any Godot project (.NET or GDScript).

1. **ADD**

   Open a terminal in the folder containing `project.godot` (e.g., `~/MyGame`) and add the web host:

   ```bash
   dnx 2dog add --web
   ```

2. **PUBLISH**

   Replace `MyGame` with your project name from `project.godot`:

   ```bash
   dotnet publish MyGame.web
   ```

3. **DONE**

   Your game and its `index.html` are in `dist/MyGame.web/`. Upload or serve that folder locally:

   ```bash
   dnx dotnet-serve -- -d dist/MyGame.web
   ```
:::

## Developing

Use official Godot, and your favorite .NET IDE.

2dog builds with [MSBuild](https://learn.microsoft.com/en-us/visualstudio/msbuild/walkthrough-using-msbuild),
which runs everywhere. 2dog's native desktop packages target Windows x64,
Linux x64, and macOS ARM64.

`dnx 2dog` backs up any existing `.sln` file to `.sln.old` and upgrades it to `.slnx`. Both Godot and modern .NET IDEs open `.slnx` directly. Added hosts appear as regular .NET projects in the solution, so you can edit, run, and debug them with your IDE or the `dotnet` CLI.

## Editing & Importing

Keep editing scenes and scripts in the official [Godot :godot-version: .NET editor](https://godotengine.org/download) as usual. You can still use `Project → Export...` for standard Godot builds with stock export templates.

2dog hosts [import changed resources automatically](/import-tool) during builds, so you do not need to run `godot --import` manually (though you still can).

Explore [Hosts](/hosts/) for desktop, mobile, and UI app types, and [Testing with xUnit](/testing/xunit) to run automated tests.

## Updating & Fixing

Your project's 2dog package versions stay pinned until you update them.

Run the latest CLI to update packages or diagnose issues:

```bash
dnx 2dog update
dnx 2dog doctor
```

## Squirrel ?!

Want a clean sandbox to try desktop hosting and unit tests? Create a fresh project (with its own `project.godot`) from the command line:

```bash
dnx 2dog new NewGame --generic --xunit
cd NewGame
dotnet run --project NewGame.2dog
dotnet test
```

To edit the project visually, open `NewGame/` in the Godot editor (for example, via the Project Manager or `godot-mono -e .` on Linux).
