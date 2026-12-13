---
title: GodotSharp
description: "API stub for GodotSharp, which 2dog exposes."
tagline: "Find your way to the familiar GodotSharp API, right inside 2dog."
---

# GodotSharp

Use the same `Godot` namespace in your C# game scripts and in your .NET
host. You can load scenes, add nodes and connect signals from either.
Your game can still include GDScript.

The host receives `2dog.godotsharp` through `2dog.engine`. For editor
APIs, reference `2dog.godotsharp.editor` and select the
[editor variant](/build-variants#editor-variants).

For Godot types, see the
[C# scripting guide](https://docs.godotengine.org/en/stable/tutorials/scripting/c_sharp/)
and [class reference](https://docs.godotengine.org/en/stable/classes/).
For host lifecycle events, 2dog adds
[`Godot.GodotInstance`](/api/godot-instance).
