---
title: Godot Unit Testing with xUnit
description: "Write your first Godot test with xUnit and choose a shared engine fixture."
tagline: "Learn how to write your first Godot test with xUnit."
keywords: "Godot xUnit, Godot C# unit testing"
---

# Testing with xUnit

Add and run an xUnit host from your Godot project directory (see [xUnit host](/hosts/xunit) for setup details):

```bash
dnx 2dog add --xunit
dotnet test --project MyGame.xunit
```

Extend the generated `BasicTests.cs` with tests for your game.

## Your first test

Put engine tests in `HeadlessCollection` and accept `HeadlessFixture` in the constructor. The fixture exposes `Engine`, `GodotInstance`, `Tree`, `Input`, and `Errors`:

```csharp
using Godot;
using twodog.Testing;
using twodog.Testing.Xunit;
using Xunit;

[Collection<HeadlessCollection>]
public class SceneTests(HeadlessFixture godot)
{
    [Fact]
    public void NodeEntersTree()
    {
        var node = new Node();
        try
        {
            godot.Tree.Root.AddChild(node);
            Assert.True(node.IsInsideTree());
        }
        finally { node.Free(); }
    }
}
```

Tests in the collection share one engine, so clean up objects each test creates. See [Writing engine tests](/testing/writing-tests) for scene loading, frame waits, signal helpers, and error checks.

## Choose a fixture

| Collection | Constructor argument | Mode |
|------------|----------------------|------|
| `HeadlessCollection` | `HeadlessFixture godot` | Headless (`--headless`); Windows, Linux, macOS |
| `RenderingCollection` | `Fixture godot` | Rendering; Windows, Linux, and macOS (via 2dog's main-thread runner) |

Keep Godot collections non-parallel. Multiple collections run sequentially, disposing one engine before starting the next. Keep headless and rendering collections in separate test projects; native Godot can crash if one process switches display modes between restarts, so 2dog rejects the switch.

::: details Custom engine arguments
Derive from `FixtureBase` and define a non-parallel collection in your test assembly (xUnit does not discover collections inside referenced DLLs):

```csharp
using twodog.Testing;
using Xunit;

public class OpenGl3Fixture()
    : FixtureBase("--rendering-driver", "opengl3");

[CollectionDefinition(DisableParallelization = true)]
public class OpenGl3Collection : ICollectionFixture<OpenGl3Fixture>;
```
:::

## Setup and test data

- **Lifecycle hooks:** Use the constructor / `IAsyncLifetime.InitializeAsync()` and `IDisposable.Dispose()` / `IAsyncLifetime.DisposeAsync()` for per-test setup and cleanup, or a custom collection fixture for shared setup ([xUnit shared context](https://xunit.net/docs/shared-context)).
- **Method data:** Use `TestMatrix.Pairwise(...)` or `TestMatrix.Combinatorial(...)` with `[Theory]` and `[MemberData]`:

```csharp
public static IEnumerable<object?[]> Cases => TestMatrix.Pairwise(
    ["easy", "hard"], [1, 2, 4], [true, false]);
```

::: warning Test data runs before the engine
Do not put Godot types such as `NodePath` or `StringName` in `MemberData`; they can crash test discovery. Pass primitive values, or set `DisableDiscoveryEnumeration = true`. See [xUnit test discovery](/known-issues/xunit-discovery).
:::

## Threading and runner rules

2dog keeps tests, async continuations, and fixture disposal on the engine's owner thread. Avoid `Task.Run` and `ConfigureAwait(false)` around Godot access.

::: details Custom entry points and test frameworks
On Windows, the collection thread is STA and 2dog supplies a comctl32 v6 manifest unless you set `ApplicationManifest`. On macOS, 2dog wraps xUnit's generated entry point so Godot collections run on the process main thread; if you supply your own entry point, call `GodotTestThread.RunMain`.

To use another xUnit test framework, set `<TwoDogGodotTestThread>false</TwoDogGodotTestThread>`, call `GodotTestThread.RunMain` from your entry point on macOS, and run collections through `GodotTestThread.Run`.
:::

## Next steps

- [Writing engine tests](/testing/writing-tests): frame waits, signals, cleanup, and error assertions
- [Simulating input](/testing/input): clicking controls and sending input events
- [xUnit configuration](/configuration/xunit): packages, MTP settings, and Editor API tests
