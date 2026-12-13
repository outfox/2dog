---
title: 2dog (generic .NET)
description: "Run and publish your Godot game as a .NET console application."
tagline: "Learn how to run and ship your Godot game as a plain .NET app."
keywords: "Godot C# console app, Native AOT, single-file publish"
---

# 2dog (generic .NET)

Run your game from a console app on Windows, Linux or macOS. You get a
normal Godot window and a C# entry point where you can run code before
the game starts.

![Illus. Moritz Voss: a white anthro dog in a hacker hoodie and glasses walking their blue Godot robot dog](../img/2dog-victory.png)

## Run the game {#use-it}

From the folder containing `project.godot`, add the host and start it.

```bash
dnx 2dog add --generic
dotnet run --project MyGame.2dog
```

Check the terminal for the name of the running scene. If you see
`no run/main_scene set in project.godot`, choose a main scene in Godot
and run the host again.

### Run without a window

Pass Godot arguments after `--`. This example runs 300 iterations without
a display and exits. If you need rendered frames, use
[`--hidden-window`](/configuration/new-tricks/hidden-window) instead.

```bash
dotnet run --project MyGame.2dog -- --headless --quit-after 300
```

## Run code before the first frame {#customize-it}

Open `MyGame.2dog/Program.cs`. Just after `engine.Start()`, the host
prints the scene name. To see the whole tree, add this line there.

```csharp
engine.Tree.Root.PrintTree();
```

For code that runs once per frame, use the loop that calls
[`engine.Update()`](/api/engine#update). To use editor APIs, select
the [editor variant](/build-variants#editor-variants).

## Publish the game {#publish-it}

```bash
dotnet publish MyGame.2dog -c Release
```

The publish folder contains the executable, .NET runtime, engine, and game pack.
Add `-r win-x64`, `-r linux-x64`, or `-r osx-arm64` to target a platform. Release
builds hide the Windows console. See
[Desktop Publishing](/configuration#desktop-publishing) for framework-dependent,
single-file, Native AOT, and ReadyToRun builds.

See [Generic .NET Configuration](/configuration/generic).
