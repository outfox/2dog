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

At the prompt, select the current scene and list its children.

```text
cd scene
ls
```

Type `pwd` to see your selection. In a C# expression, `here` is the selected
node and `$Child` refers to a child named `Child` with its C# type.

You can also use `engine`, `tree`, `root` and `scene` directly. For example,
add a node to the root, inspect its path, then queue it for deletion.

```csharp
var node = new Node { Name = "FromRepl" };
root.AddChild(node);
node.GetPath()
node.QueueFree();
```

### Choose how the prompt reads input

The host imports Godot and common .NET namespaces. Switching modes keeps
your variables and selection.

| Mode              | Input                                                               |
|-------------------|---------------------------------------------------------------------|
| `:auto` (default) | C# and shell-like commands                                          |
| `:sh`             | Shell-like commands, with C# expressions for properties and methods |
| `:cs`             | C# statements, declarations, and expressions                        |

Use Tab to complete a name, Shift+Enter for another line and the Up and
Down keys for history. Type `:help` for commands or `:exit` to leave.

Press Ctrl+C or enter `:cancel` to cancel queued work. Pass `ct` to
asynchronous waits so they can stop too. Keep Godot calls on the engine
thread.

## Scratch Worlds

`world` is your default scratch world. Create isolated viewports with their own 2D/3D physics (sharing `SceneTree` and singletons) via `worlds`:

```csharp
worlds.Add("lab", "res://other.tscn"); // omit path for an empty world
worlds["lab"].Scene.GetChildren()
worlds.Remove("lab");
```

## Coding Agents

Start the host in one terminal and leave it running.

```bash
dotnet run --project MyGame.repl -- --repl-listen mygame
```

In another terminal, use the same session name for both commands. The
second command lists the children of the scene selected by the first.

```bash
dnx 2dog repl exec -s agent --timeout 30 'cd scene'
dnx 2dog repl exec -s agent --timeout 30 'here.GetChildren()'
```

Named sessions keep variables, node selection, and scratch worlds across calls. See [`2dog repl`](/cli/repl) for session management, JSON output, and terminal attachment, and [`2dog skill`](/cli/skill) (or `:help agents`) to install the agent guide.

See [REPL Configuration](/configuration/repl).
