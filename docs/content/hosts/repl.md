---
title: C# REPL
description: "Explore and change a running Godot game with C# and shell-like commands."
tagline: "Select a node in your running game and inspect it with C#."
keywords: "Godot REPL, C# REPL, live Godot scripting"
---

# C# REPL

Use the C# prompt to inspect a scene without restarting the game. You
can select a node by name, read its properties and change it while the
game runs.

![Illus. Diego Rago: a white anthro dog in a hacker hoodie playing tug of war with their robot dog](../img/2dog-tugofwar.png)

::: danger Experimental
Anyone with access to this prompt can run arbitrary C# in your game.
Give access only to trusted users. Calls such as `tree.Free()` can
destroy the running scene tree.
:::

## Start the prompt {#use-it}

In the folder containing `project.godot`, add the host once and start it.
For a new project, use `dnx 2dog new MyGame --repl` in the parent folder,
then switch to `MyGame` and run the second command.

```bash
dnx 2dog add --repl
dotnet run --project MyGame.repl
```

## Inspect the scene {#interactive-session}

At the prompt, select the current scene and list its children. In a new
2dog game, look for `CenterContainer` in the list.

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

Look for `/root/FromRepl` after the third line. The last line schedules
the new node for deletion.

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

## Try a scene in a separate viewport {#scratch-worlds}

Use `world` for the default scratch viewport. To try another scene, add a
named viewport with `worlds`. Replace `res://other.tscn` with your scene
path. Each viewport has its own 2D and 3D physics, but shares the same
`SceneTree` and singletons.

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

A named session keeps your variables, selection and scratch worlds.
Run `dnx 2dog repl close agent` when you finish.

See [`2dog repl`](/cli/repl) for JSON output and session commands. To
install the agent guide, use [`2dog skill`](/cli/skill). To read it in
the terminal, enter `:help agents`.

For headless runs and connection options, see [REPL Configuration](/configuration/repl).
