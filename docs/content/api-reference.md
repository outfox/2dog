---
title: API Reference
description: "Overview of the deliberately small 2dog API: twodog.Engine, Godot.GodotInstance, the twodog.Testing fixtures, xUnit collections, and object lifetimes at a glance."
tagline: "Take a quick tour of the small API that puts Godot in your .NET app."
---

# API Reference

The 2dog API is deliberately small. Use `twodog.Engine` to own one Godot
instance in an app host, or use the test fixtures when xUnit or NUnit owns the
process.

## `twodog` (`2dog.engine`)

| Type                                                      | Use it to                                               |
|-----------------------------------------------------------|---------------------------------------------------------|
| [`Engine`](/api/engine)                                   | Configure, start, run, and stop embedded Godot          |
| [`GodotErrorLog`](/api/engine#captureerrors-and-errors)   | Collect and assert Godot native errors and warnings     |
| [`UriActivationMode`](/api/engine#prepareuristartup)      | Reuse a running instance or launch a new one for links  |

## `Godot` (`2dog.godotsharp`)

| Type                                       | Use it to                                                             |
|--------------------------------------------|-----------------------------------------------------------------------|
| [`GodotInstance`](/api/godot-instance)     | Access the borrowed compatibility handle returned by `Engine.Start()` |
| [GodotSharp](/api/godotsharp)              | Use standard Godot nodes, resources, scenes, and engine APIs          |

2dog adds `GodotInstance` to the GodotSharp API. For nodes, resources, scenes,
and other engine types, use the
[Godot class reference](https://docs.godotengine.org/en/stable/classes/).

## Testing (`2dog.engine`, `2dog.xunit`, `2dog.nunit`)

| Namespace / Type                                                              | Package      | Use it to                                                |
|-------------------------------------------------------------------------------|--------------|----------------------------------------------------------|
| `twodog.Testing`: [`FixtureBase`](/api/fixture-base#fixturebase), [`HeadlessFixture`](/api/fixture-base#headlessfixture), [`Fixture`](/api/fixture-base#fixture) | `2dog.engine` | Own a headless, rendered, or custom-arg Godot test engine |
| `twodog.Testing`: [`TestInput`](/testing/input)                               | `2dog.engine` | Click controls and send viewport or input-server events  |
| `twodog.Testing.Xunit`: [`HeadlessCollection`, `RenderingCollection`](/api/fixture-base#collections) | `2dog.xunit`  | Share one non-parallel fixture across xUnit test classes |
| `twodog.Testing.NUnit`: [`GodotTestFixture`, `GodotRenderingTestFixture`](/api/fixture-base#nunit-fixtures) | `2dog.nunit`  | Own one sequential engine per NUnit fixture class        |

## `twodog.fixture` (`2dog.engine`)

| Type                                                  | Use it to                                                              |
|-------------------------------------------------------|------------------------------------------------------------------------|
| [`AssemblyPreloader`](/api/assembly-preloader)        | Preload game assemblies into the default ALC before `Engine.Start()`   |

## Lifetime at a Glance

`Engine` owns the native instance: call `Start()`, drive frames with `Update()`
or `Run()`, use `RequestQuit()` for graceful shutdown, and dispose when done
(`Dispose()` on desktop; `await DisposeAsync()` or `Completion` in a browser).
Wait for `Completion` before starting another `Engine`. See
[`twodog.Engine`](/api/engine) and [Single Godot Instance](/known-issues/single-instance).
