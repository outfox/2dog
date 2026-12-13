---
title: Fixtures
description: "Choose a Godot fixture for headless or windowed tests in xUnit and NUnit."
tagline: "Share a running engine across tests or pass your own startup arguments."
---

# Fixtures

Start with a headless fixture for scenes, resources and game logic.
Choose a rendering fixture when the test needs a window or rendered
frames. The fixture starts Godot for the tests that share it.

| Type | Package | Use |
|------|---------|-----|
| [`HeadlessFixture`](#headlessfixture) | `2dog.engine` | Test scenes and game logic without a display |
| [`Fixture`](#fixture) | `2dog.engine` | Test windows or rendered frames |
| [`FixtureBase`](#fixturebase) | `2dog.engine` | Pass custom Godot arguments |
| [`HeadlessCollection`, `RenderingCollection`](#collections) | `2dog.xunit` | Non-parallel xUnit collections sharing one fixture across test classes |
| [`GodotTestFixture`, `GodotRenderingTestFixture`](#nunit-fixtures) | `2dog.nunit` | Sequential NUnit base classes owning one engine per fixture class |

## `FixtureBase` {#fixturebase}

```csharp
public abstract class FixtureBase : IDisposable
```

Use `twodog.Testing` from the `2dog.engine` package.

The fixture locates your game and preloads its C# assemblies. It starts
Godot with error capture on and skips the configured main scene.
Load the scene you want to test explicitly.

```csharp
protected FixtureBase(params string[] cmdLineArgs)
```

Pass any extra Godot arguments to the base constructor. Keep headless and
rendering fixtures in separate test projects. Switching modes in the same
process throws `InvalidOperationException`, even after disposal.

### Properties

| Property | Type | Description |
|----------|------|-------------|
| `Engine` | `twodog.Engine` | Engine owned by the fixture |
| `GodotInstance` | `Godot.GodotInstance` | Borrowed compatibility handle |
| `Tree` | `Godot.SceneTree` | Active scene tree |
| `Input` | `twodog.Testing.TestInput` | Control clicks, viewport routing, and input-server events ([Simulating input](/testing/input)) |
| `Errors` | `twodog.GodotErrorLog` | Unconsumed Godot errors and warnings reported since startup |
| `CheckErrorsOnDispose` | `bool` | When `true`, fails disposal if errors remain in `Errors` (enabled by `2dog.xunit`) |

### `Errors` {#errors}

If you trigger a Godot warning or error on purpose, check it with
`Errors.Expect("substring")`. This verifies and consumes the pending
reports. `Errors.Drain()` clears them without checking the message.

`FixtureBase` sets `CaptureErrors = true`. Both xUnit and NUnit fail a test
if reports remain unchecked. See [Expect Godot errors](/testing/writing-tests#expect-godot-errors).

### `Dispose`

Let the test framework call `Dispose()`. It shuts down the engine, then
checks for remaining reports if `CheckErrorsOnDispose` is `true`. Any
unchecked reports cause a `GodotErrorException`.

## `HeadlessFixture` {#headlessfixture}

```csharp
public class HeadlessFixture : FixtureBase
```

Starts Godot with `--headless`.

## `Fixture` {#fixture}

```csharp
public class Fixture : FixtureBase
```

Starts Godot with rendering enabled and [`--no-taskbar`](/configuration/new-tricks/no-taskbar).
To render without a visible window, pass
[`--hidden-window`](/configuration/new-tricks/hidden-window) to a custom
fixture derived from `FixtureBase`.

## xUnit Collections {#collections}

```csharp
public class HeadlessCollection : ICollectionFixture<HeadlessFixture>
public class RenderingCollection : ICollectionFixture<Fixture>
```

The `2dog.xunit` package compiles both collections into your test assembly
so xUnit can discover them. Import `twodog.Testing.Xunit` and
[choose a collection](/testing/xunit) to share one fixture across test
classes. Tests in the collection run in sequence.

To pass custom Godot arguments, derive from `FixtureBase`. For example,
this collection runs rendering tests with OpenGL.

```csharp
using twodog.Testing;
using Xunit;

public class OpenGl3Fixture()
    : FixtureBase("--rendering-driver", "opengl3");

[CollectionDefinition(DisableParallelization = true)]
public class OpenGl3Collection : ICollectionFixture<OpenGl3Fixture>;
```

## NUnit Fixtures {#nunit-fixtures}

```csharp
public abstract class GodotTestFixture
public abstract class GodotRenderingTestFixture : GodotTestFixture
```

Import `twodog.Testing.NUnit` from the `2dog.nunit` package.
Derive from `GodotTestFixture` for a headless test or
`GodotRenderingTestFixture` for a window. Tests in each class run in
sequence and share `EngineFixture`. Override `CreateFixture()` to pass
custom arguments. See [Testing with NUnit](/testing/nunit).
