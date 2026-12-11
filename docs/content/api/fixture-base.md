---
title: Fixtures
description: "API reference for 2dog's test fixtures and xUnit collections: FixtureBase, HeadlessFixture, Fixture, HeadlessCollection and RenderingCollection."
tagline: "Learn how test fixtures own a Godot instance for your tests."
---

# Fixtures

Each fixture starts and owns one Godot engine for the tests that use it.

| Type | Package | Use |
|------|---------|-----|
| [`HeadlessFixture`](#headlessfixture) | `2dog.engine` | Starts Godot with `--headless`; default for logic, scenes, resources, and CI |
| [`Fixture`](#fixture) | `2dog.engine` | Starts Godot with rendering, for displays, rendered frames, or windows |
| [`FixtureBase`](#fixturebase) | `2dog.engine` | Base class; derive from it to pass custom Godot arguments |
| [`HeadlessCollection`, `RenderingCollection`](#collections) | `2dog.xunit` | Non-parallel xUnit collections sharing one fixture across test classes |
| [`GodotTestFixture`, `GodotRenderingTestFixture`](#nunit-fixtures) | `2dog.nunit` | Sequential NUnit base classes owning one engine per fixture class |

## `FixtureBase` {#fixturebase}

```csharp
public abstract class FixtureBase : IDisposable
```

**Package:** `2dog.engine`  
**Namespace:** `twodog.Testing`

Resolves the Godot project directory, preloads game assemblies, enables error capture, and starts Godot without its configured main scene.

```csharp
protected FixtureBase(params string[] cmdLineArgs)
```

Passes arguments to Godot unchanged. One process supports either headless or rendering fixtures, not both; switching modes throws `InvalidOperationException`.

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

Starts the engine with `CaptureErrors = true`. `2dog.xunit` and `2dog.nunit` fail tests that leave unconsumed errors or warnings in `Errors`. Use `Errors.Expect("substring")` to consume and assert expected reports, or `Errors.Drain()` to clear them; see [Expect Godot errors](/testing/writing-tests#expect-godot-errors).

### `Dispose`

Disposes the owned `Engine` and, when `CheckErrorsOnDispose` is `true`, throws `GodotErrorException` if unconsumed errors remain. Let the test framework invoke it.

## `HeadlessFixture` {#headlessfixture}

```csharp
public class HeadlessFixture : FixtureBase
```

Starts Godot with `--headless`.

## `Fixture` {#fixture}

```csharp
public class Fixture : FixtureBase
```

Starts Godot with rendering enabled.

## xUnit Collections {#collections}

```csharp
public class HeadlessCollection : ICollectionFixture<HeadlessFixture>
public class RenderingCollection : ICollectionFixture<Fixture>
```

**Package:** `2dog.xunit`  
**Namespace:** `twodog.Testing.Xunit`

Compiled into your test assembly for xUnit discovery. Each collection is non-parallel and shares one fixture across its test classes; see [Testing with xUnit](/testing/xunit).

To pass custom Godot arguments, derive from `FixtureBase` and define a non-parallel collection:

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

**Package:** `2dog.nunit`  
**Namespace:** `twodog.Testing.NUnit`

Sequential NUnit base classes exposing `EngineFixture` (`FixtureBase`); override `CreateFixture()` for custom arguments. See [Testing with NUnit](/testing/nunit).
