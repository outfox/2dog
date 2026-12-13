---
title: Godot.GodotInstance
description: "Engine.Start() returns a GodotInstance that accepts focus, pause and resume events."
tagline: "Tell Godot when your app loses focus or pauses."
---

# `Godot.GodotInstance`

If your UI framework owns the window, use the handle returned by
[`Engine.Start()`](/api/engine#start) to tell Godot when the app gains
focus, pauses or resumes. Save the handle when you start the engine.

```csharp
var instance = engine.Start();
```

For example, call `instance.FocusOut()` when your window loses focus and
`instance.FocusIn()` when it regains focus.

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

Advances one frame and returns `true` when Godot requests exit. If you're
switching to [`Engine.Update()`](/api/engine#update), reverse the loop
condition. `Update()` returns `false` on exit.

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

Forward focus changes from your window. In the generic desktop host,
Godot's display server handles focus automatically.

### `Pause` and `Resume`

```csharp
public void Pause()
public void Resume()
```

Call `Pause()` when your UI framework suspends the app and `Resume()`
when it resumes.
