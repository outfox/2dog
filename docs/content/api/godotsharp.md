---
title: GodotSharp
description: "Use GodotSharp to access the scene tree from C# scripts and .NET hosts."
tagline: "Find the scene your host loaded and work with its nodes in C#."
---

# GodotSharp

Use the same `Godot` namespace in your C# game scripts and in your .NET
host. You can load scenes, add nodes and connect signals from either.
Your game can still include GDScript.

For example, to see which scene the host loaded, add this line after
[`engine.Start()`](/api/engine#start) in the generic host's `Program.cs`.

```csharp
Godot.GD.Print(engine.Tree.CurrentScene?.SceneFilePath);
```

With a main scene called `main.tscn` in the project root, look for
`res://main.tscn` in the console. [Test fixtures](/api/fixture-base) skip
the main scene, so `CurrentScene` can be null.

The host receives `2dog.godotsharp` through `2dog.engine`. For editor
APIs, reference `2dog.godotsharp.editor` and select the
[editor variant](/build-variants#editor-variants).

For Godot types, see the
[C# scripting guide](https://docs.godotengine.org/en/stable/tutorials/scripting/c_sharp/)
and [class reference](https://docs.godotengine.org/en/stable/classes/).
For host lifecycle events, 2dog adds
[`Godot.GodotInstance`](/api/godot-instance).
