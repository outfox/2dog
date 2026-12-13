---
title: Godot.GodotInstance
description: "API reference for Godot.GodotInstance, the borrowed compatibility handle returned by Engine.Start()."
tagline: "Learn what Engine.Start() hands you, and how to use it safely."
---

# `Godot.GodotInstance`

If your UI framework owns the window, use the handle returned by
[`Engine.Start()`](/api/engine#start) to tell Godot when the app gains
focus, pauses or resumes.

```csharp
public partial class GodotInstance : GodotObject
```

Let [`twodog.Engine`](/api/engine) run the frame loop and shut down Godot.
It owns the native instance. Don't construct or dispose `GodotInstance`
yourself, even though it inherits `IDisposable` through `GodotObject`.

The `2dog.engine` package brings in `2dog.godotsharp`, which adds this type
to the `Godot` namespace. It isn't available in stock Godot.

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
