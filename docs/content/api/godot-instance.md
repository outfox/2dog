---
title: Godot.GodotInstance
description: "API reference for Godot.GodotInstance, the borrowed compatibility handle returned by Engine.Start()."
tagline: "Learn what Engine.Start() hands you, and how to use it safely."
---

# `Godot.GodotInstance`

Borrowed compatibility handle returned by [`twodog.Engine.Start()`](/api/engine#start).

```csharp
public partial class GodotInstance : GodotObject
```

**Package:** `2dog.godotsharp` (pulled transitively by `2dog.engine`)  
**Namespace:** `Godot`

`GodotInstance` is exposed by 2dog's libgodot bindings and is not present in stock Godot. Obtain it from [`twodog.Engine.Start()`](/api/engine#start) rather than constructing it directly. `GodotObject` implements `IDisposable`, but `Engine` owns the native instance, so do not dispose this handle. For frame loops, quit requests, and teardown, prefer [`twodog.Engine`](/api/engine).

## Compatibility Methods

### `Iteration`

```csharp
public bool Iteration()
```

Processes one main-loop frame and returns `true` when Godot requests exit. In new host code, call [`Engine.Update()`](/api/engine#update) instead (which returns `false` on exit).

### `IsStarted`

```csharp
public bool IsStarted()
```

Returns whether this instance has finished starting.

### `FocusIn` and `FocusOut`

```csharp
public void FocusIn()
public void FocusOut()
```

Notify Godot that the host gained or lost focus. Generic desktop hosts let Godot's display server handle focus automatically.

### `Pause` and `Resume`

```csharp
public void Pause()
public void Resume()
```

Notify Godot that the host application paused or resumed. Useful when an outer UI framework owns the window lifecycle.
