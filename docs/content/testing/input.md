---
title: Simulating Input
description: "Click Godot controls and send keyboard events in xUnit and NUnit tests."
tagline: "Learn how to click buttons and press keys in your Godot tests."
keywords: "Godot C# unit testing, Godot input simulation"
---

# Simulating input

Use `godot.Input` (`twodog.Testing.TestInput`) on the engine's owner thread to drive Godot's input system. In NUnit, add `var godot = EngineFixture;` inside your test.

## Click a control

Run one engine frame to update layout, click the control, and assert the result (see [Check a signal](/testing/writing-tests#check-a-signal) for `GodotAssert.ExpectSignal`):

```csharp
godot.Engine.Update();
using var pressed = GodotAssert.ExpectSignal(playButton, BaseButton.SignalName.Pressed);
godot.Input.Click(playButton);
pressed.AssertEmitted();
```

`Click(control)` aims at the control's center in its owning viewport and sends motion, press, and release events without advancing frames. Both `Click` overloads accept an optional `MouseButton button = MouseButton.Left`.

| Aim at | Call |
|--------|------|
| A point within a control | `godot.Input.Click(playButton, localPosition: new Vector2(10, 10))` |
| Right-click a control | `godot.Input.Click(playButton, button: MouseButton.Right)` |
| A point in the root viewport | `godot.Input.Click(new Vector2(80, 40))` |
| A point in another viewport | `godot.Input.Click(new Vector2(80, 40), viewport: gameViewport)` |

::: tip Give headless UI tests enough room
Headless root windows can start at minimum size, breaking layout and hit testing. Resize `godot.Tree.Root` to the project viewport before adding your scene, run one engine frame, and restore `root.Size` in `finally`, or host isolated controls inside a `SubViewport` with an explicit `Size`:

```csharp
var viewport = new SubViewport { Size = new Vector2I(400, 300) };
try
{
    godot.Tree.Root.AddChild(viewport);
    // Add controls, call godot.Engine.Update(), then click.
}
finally { viewport.Free(); }
```
:::

::: details What can block a click?
Godot performs normal hit testing and event consumption, so foreground controls, mouse filters, clipping, hidden/disabled controls, paused processing, viewport input suppression, or an `_Input` handler can block or consume the click.

`Click(control)` targets the control's owning viewport directly. To test outer overlays or `SubViewportContainer` forwarding, click coordinates in the outer viewport. To test OS window focus or platform event delivery, use a rendering fixture.
:::

## Send keyboard or custom events

`PushToViewport(inputEvent, viewport)` routes an `InputEvent` in viewport coordinates (`viewport` defaults to the fixture's root viewport). Keyboard events go to the focused control; click it or press Tab first if testing focus.

```csharp
using var down = new InputEventKey { Keycode = Key.Space, Pressed = true };
using var up = new InputEventKey { Keycode = Key.Space, Pressed = false };
try { godot.Input.PushToViewport(down, gameViewport); }
finally { godot.Input.PushToViewport(up, gameViewport); }
```

Touch, drag, and wheel events work the same way. Dispose custom events you create.

::: details Hover in a standalone SubViewport
For a manually managed `SubViewport`, call `viewport.NotifyMouseEntered()` and `NotifyMouseExited()` yourself; windows and `SubViewportContainer` normally send those notifications during forwarding.
:::

## Test code that polls Input

Choose the delivery method based on what your game reads:

| Method | Delivery | Updates global `Godot.Input` state? |
|--------|----------|-------------------------------------|
| `Click` / `PushToViewport` | Local viewport routing | No |
| `Send` | Godot's input server and window routing | Yes |

Use `Send` when code polls `IsKeyPressed`, `IsMouseButtonPressed`, or input actions:

```csharp
using var down = new InputEventKey { Keycode = Key.F13, Pressed = true };
using var up = new InputEventKey { Keycode = Key.F13, Pressed = false };
try
{
    godot.Input.Send(down);
    // Godot.Input.IsKeyPressed(Key.F13) is now true.
    godot.Engine.Update();
}
finally { godot.Input.Send(up); }
```

## Spoof mouse movement

Send `InputEventMouseMotion` to test hover, `_Input`, or code polling the root viewport's mouse position:

```csharp
using var motion = new InputEventMouseMotion
{
    Position = new Vector2(80, 40),
    GlobalPosition = new Vector2(80, 40),
    Relative = new Vector2(10, 0),
    ScreenRelative = new Vector2(10, 0)
};
godot.Input.Send(motion);
```

`Send` uses window coordinates; with stretch scaling, transform logical points using `godot.Tree.Root.GetFinalTransform() * viewportPosition`. Set `Relative` when the code under test reads motion deltas.

`PushToViewport(motion, viewport)` uses viewport coordinates and updates a standalone `SubViewport`'s local mouse position, but leaves global `Godot.Input` state (and the headless root's `GetMousePosition()`) unchanged. Neither method moves the OS cursor.

::: warning Release held input
Always release keys, actions, and mouse buttons in `finally`, because the fixture is shared across tests. Use distinct event objects for press and release, and never route the same event through both `Send` and `PushToViewport`.
:::

::: details Input-server behavior
`Send` calls `Input.ParseInputEvent` and immediately calls `Input.FlushBufferedEvents()`, applying project input emulation and window routing. Consuming an event in GUI does not clear global polling state. See Godot's [`Viewport.PushInput`](https://docs.godotengine.org/en/stable/classes/class_viewport.html#class-viewport-method-push-input) and [`Input.ParseInputEvent`](https://docs.godotengine.org/en/stable/classes/class_input.html#class-input-method-parse-input-event) docs.
:::
