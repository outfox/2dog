---
title: API Reference
description: "Overview of the deliberately small 2dog API: twodog.Engine, Godot.GodotInstance, the twodog.Testing fixtures, xUnit collections, and object lifetimes at a glance."
tagline: "Take a quick tour of the small API that puts Godot in your .NET app."
---

# API Reference

To run Godot from your .NET app, start with [`twodog.Engine`](/api/engine#example).
For a test project, choose a [fixture](/api/fixture-base) and let the test
framework manage the engine.

## Run Godot in an app

The `2dog.engine` package provides these types in the `twodog` namespace.

| Type                                                      | Use it to                                               |
|-----------------------------------------------------------|---------------------------------------------------------|
| [`Engine`](/api/engine)                                   | Configure, start, run, and stop embedded Godot          |
| [`GodotErrorLog`](/api/engine#captureerrors-and-errors)   | Collect and assert Godot native errors and warnings     |
| [`UriActivationMode`](/api/engine#prepareuristartup)      | Reuse a running instance or launch a new one for links  |

If your custom host refers to game classes directly, see
[`twodog.fixture.AssemblyPreloader`](/api/assembly-preloader) for how to
load them before startup.

## Use Godot types

Use [GodotSharp](/api/godotsharp) in the `Godot` namespace for scenes,
nodes and resources. The [Godot class reference](https://docs.godotengine.org/en/stable/classes/)
covers the engine types. 2dog adds [`GodotInstance`](/api/godot-instance)
for hosts that need to forward focus and pause events.

## Testing

Choose a [fixture](/api/fixture-base) for the kind of test you're writing.
The `twodog.Testing` namespace comes from `2dog.engine`.

| Task | API |
| --- | --- |
| Test a scene without a display | [`HeadlessFixture`](/api/fixture-base#headlessfixture) |
| Check a rendered frame | [`Fixture`](/api/fixture-base#fixture) |
| Pass custom engine arguments | [`FixtureBase`](/api/fixture-base#fixturebase) |
| Click a control or press a key | [`TestInput`](/testing/input) |

For xUnit, [share a fixture across a collection](/api/fixture-base#collections)
with `2dog.xunit`. In NUnit, [start an engine for each fixture class](/api/fixture-base#nunit-fixtures)
with `2dog.nunit`.

## Lifetime at a glance

Call `Start()` once. Use `Update()` for a single frame or `Run()` for the
whole loop. Call `RequestQuit()` to ask Godot to stop.

On desktop, dispose the engine after the loop. In a browser, await
`DisposeAsync()`. Wait for `Completion` before
[starting the next engine](/known-issues/single-instance).
