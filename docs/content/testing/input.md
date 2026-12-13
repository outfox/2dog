---
title: Simulating Input
description: "Click Godot controls and send keyboard events in xUnit and NUnit tests."
tagline: "Learn how to click buttons and press keys in your Godot tests."
keywords: "Godot C# unit testing, Godot input simulation"
---

# Simulating input

To check what happens when someone presses a button, click the control
with `godot.Input.Click`. If your game checks whether a key is held down
in `_Process`, [send the event to the input server](#test-code-that-polls-input)
instead.

Run these examples on the engine's thread. In NUnit, start your test
with `var godot = EngineFixture;`.

## Click a control

After adding the button to the scene, run a frame so Godot can lay it out.
[Listen for the signal](/testing/writing-tests#check-a-signal) before
clicking to catch an immediate response.

```csharp
godot.Engine.Update();
using var pressed = GodotAssert.ExpectSignal(playButton, BaseButton.SignalName.Pressed);
godot.Input.Click(playButton);
pressed.AssertEmitted();
```

A click moves to the center of the control, presses the left mouse button
and releases it. No frames pass between these events. Both overloads let
you choose another mouse button.

| Aim at | Call |
|--------|------|
| A point within a control | `godot.Input.Click(playButton, localPosition: new Vector2(10, 10))` |
| Right-click a control | `godot.Input.Click(playButton, button: MouseButton.Right)` |
| A point in the root viewport | `godot.Input.Click(new Vector2(80, 40))` |
| A point in another viewport | `godot.Input.Click(new Vector2(80, 40), viewport: gameViewport)` |

::: tip Give headless UI tests enough room
A headless window may start too small for your controls. Set
`godot.Tree.Root.Size` to the project viewport size before adding the
scene, then run one frame. Restore the original size in `finally`.

For a single control, you can give it a viewport of its own.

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
Check whether the button is visible, enabled and inside the viewport.
Look for an overlay, a mouse filter or clipping. Paused processing,
disabled viewport input or an `_Input` handler can also prevent delivery.

`Click(control)` targets the control's own viewport. To test an overlay
or forwarding through a `SubViewportContainer`, click a point in the
outer viewport. To test OS window focus, use a rendering fixture.
:::

## Send keyboard or custom events

Click the control or press Tab to give it keyboard focus. To send a
spacebar press to that viewport, create separate press and release events.
Release the key in `finally` so the next test doesn't inherit a held key.

`PushToViewport` uses viewport coordinates. Omit the viewport argument to
send the event to the fixture's root viewport.

```csharp
using var down = new InputEventKey { Keycode = Key.Space, Pressed = true };
using var up = new InputEventKey { Keycode = Key.Space, Pressed = false };
try { godot.Input.PushToViewport(down, gameViewport); }
finally { godot.Input.PushToViewport(up, gameViewport); }
```

Touch, drag, and wheel events work the same way. Dispose custom events you create.

::: details Hover in a standalone SubViewport
Windows and `SubViewportContainer` normally notify the viewport when the
pointer enters or leaves. If you manage a `SubViewport` yourself, call
`viewport.NotifyMouseEntered()` before sending motion events and
`viewport.NotifyMouseExited()` when the pointer leaves.
:::

## Test code that polls Input

| Method | Delivery | Updates global `Godot.Input` state? |
|--------|----------|-------------------------------------|
| `Click` / `PushToViewport` | Local viewport routing | No |
| `Send` | Godot's input server and window routing | Yes |

Use `Send` when your game polls `IsKeyPressed`, `IsMouseButtonPressed`
or input actions. This example holds F13 for one frame.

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

To test hover or `_Input`, send an `InputEventMouseMotion`. This example
moves the pointer ten pixels to the right, ending at (80, 40).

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

`Send` expects window coordinates. If your project stretches the viewport,
convert the logical point with
`godot.Tree.Root.GetFinalTransform() * viewportPosition`. Set `Relative`
when your code reads motion deltas.

For a standalone `SubViewport`, use `PushToViewport(motion, viewport)` with
local coordinates. This updates that viewport's mouse position. Global
input and the headless root's `GetMousePosition()` stay unchanged.

Neither method moves the OS cursor. Send each event through one route
only and release held actions and mouse buttons in `finally`.

::: details Input-server behavior
When a control consumes an event, your game can still read the key or
button state through `Godot.Input`. `Send` calls `Input.ParseInputEvent`
and immediately flushes buffered events with `Input.FlushBufferedEvents()`.
Godot applies the project's input emulation and window routing settings.

See Godot's [`Viewport.PushInput`](https://docs.godotengine.org/en/stable/classes/class_viewport.html#class-viewport-method-push-input) and
[`Input.ParseInputEvent`](https://docs.godotengine.org/en/stable/classes/class_input.html#class-input-method-parse-input-event) docs.
:::
