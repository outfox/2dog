---
title: C# REPL
description: "Explore and change a running Godot game with C# and shell-like commands."
tagline: "Learn how to explore and change a running game live, with C# and shell-like commands."
keywords: "Godot REPL, C# REPL, live Godot scripting"
---

# C# REPL

Add an interactive C# prompt to inspect and modify a running Godot game live.

![Illus. Diego Rago: a white anthro dog in a hacker hoodie playing tug of war with their robot dog](../img/2dog-tugofwar.png)
*"Be a nice dogbot. Share that assembly load context!"*

::: danger Experimental – trusted users only
This host runs arbitrary C# inside your live game. Give access only to trusted users, and avoid destructive calls like `tree.Free()`.
:::

## Use It

Run from your Godot project directory (or `dnx 2dog new MyGame --repl` for a new project):

```bash
dnx 2dog add --repl
dotnet run --project MyGame.repl
```

## Interactive Session

Navigate the live scene tree with `ls`, `cd`, and `pwd`, and access children with `$Child` (typed to that child's live C# type). Built-in globals `engine`, `tree`, `root`, `scene`, and `here` expose the running game with Godot and common .NET namespaces imported:

```csharp
cd scene
ls
var node = new Node { Name = "FromRepl" };
root.AddChild(node);
node.QueueFree();
```

| Mode              | Input                                                               |
|-------------------|---------------------------------------------------------------------|
| `:auto` (default) | C# and shell-like commands                                          |
| `:sh`             | Shell-like commands, with C# expressions for properties and methods |
| `:cs`             | C# statements, declarations, and expressions                        |

Switching modes keeps variables and node selection. Use `:help`, `:exit`, Tab completion, Shift+Enter for multiline input, Up/Down history, and Ctrl+C or `:cancel` to cancel queued work. Pass `ct` to async waits for cancellation, and keep Godot API calls on the engine thread.

## Scratch Worlds

`world` is your default scratch world. Create isolated viewports with their own 2D/3D physics (sharing `SceneTree` and singletons) via `worlds`:

```csharp
worlds.Add("lab", "res://other.tscn"); // omit path for an empty world
worlds["lab"].Scene.GetChildren()
worlds.Remove("lab");
```

## Coding Agents

Start the host listening on a local named pipe so scripts or coding agents can drive it:

```bash
dotnet run --project MyGame.repl -- --repl-listen mygame
dnx 2dog repl exec -s agent --timeout 30 'cd scene'
dnx 2dog repl exec -s agent --timeout 30 'here.GetChildren()'
```

Named sessions keep variables, node selection, and scratch worlds across calls. See [`2dog repl`](/cli/repl) for session management, JSON output, and terminal attachment, and [`2dog skill`](/cli/skill) (or `:help agents`) to install the agent guide.

See [REPL Configuration](/configuration/repl).
