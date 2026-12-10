---
title: Getting Started
description: "Run Godot inside .NET applications with desktop, web, and test hosts."
tagline: "Take Godot for a walk! Learn how to run your game in .NET in minutes."
keywords: "embed Godot in .NET, Godot C# web export"
---

# Let's take Godot for a walk!

**2dog** embeds **Godot** inside **.NET** applications. Use it to build games, apps, and tools for **desktop**, **web**, and **mobile**. It makes build automation simpler, has templates that connect to **UI** frameworks and **web servers**, and lets you run automated **tests** in your IDE.

![Illus. Diego Rago: a white anthro dog in a hacker hoodie and glasses walking their blue godot robot dog](img/2dog-walkies-big.png)
*(illustration by [Diego Rago](https://diegorago.com) - Dogbot and Lucky!)*

## From stock Godot to the browser!

Things you can do with 2dog may be complex, so we try to make it extra friendly for developers.

::: tip You'll need the [.NET 10 SDK](https://dotnet.microsoft.com/download) and a Godot project (.NET or otherwise).

1. **ADD**

   Open a terminal in the folder containing `project.godot` (for example,
   `~/MyGame`) and add the web host.

   ```bash
   dnx 2dog add --web
   ```

2. **PUBLISH**

   Replace `MyGame` with your project name from `project.godot`.

   ```bash
   dotnet publish MyGame.web
   ```

3. **DONE**

   Your game or app and its `index.html` are in `dist/MyGame.web/`.
   To try it locally, serve that folder and open the URL printed in the terminal.

   ```bash
   dnx dotnet-serve -- -d dist/MyGame.web
   ```
:::


## Developing
Just use Godot or your favorite IDE. 2dog builds with [MSBuild](https://learn.microsoft.com/en-us/visualstudio/msbuild/walkthrough-using-msbuild), which runs on Windows x64, Linux x64, or macOS ARM64. 

2dog makes a backup of your `.sln` file as `.sln.old`, then upgrades it to the newer `.slnx` format. You can open the `.slnx` file in your IDE or editor of choice. Godot understands both solution formats.

The hosts you add appear as projects inside the solution, where you can extend and debug them as normal .NET projects. Use your IDE or the `dotnet` CLI to build, run, and debug them.


## Editing & Importing
Keep editing scenes and scripts in Godot as usual! Continue to use the official
[Godot :godot-version: .NET editor](https://godotengine.org/download) to edit scenes and develop your game. Use `Project→Export...` to make classic Godot builds with the familiar export templates.

2dog hosts import changed resources automatically, so you do not need `godot --import`. (You can still run it, of course.)

See [Hosts](/hosts/) for more .NET app types, and [Testing with xUnit](/testing/xunit) for tests.
*(it's awesome!)*


## Updating & Fixing
The 2dog packages in your project stay at their pinned versions until you update them. Run the latest tool to update them or to check for problems:

```bash
dnx 2dog update
dnx 2dog doctor
```

## Squirrel ?!


2dog can do a lot more. For example, it can run unit tests and embed your game in other applications and UIs. It is safest to try this in a completely fresh project, and *you know you wanted to start a new game project anyway!*


To create a new project from the command line, with its own `project.godot`, run:

```bash
dnx 2dog new NewGame --generic --xunit
cd NewGame
dotnet run --project NewGame.2dog
dotnet test
godot-mono -e . # or open it in the Godot project picker, etc.
```
