---
title: Godot Unit Testing with xUnit
description: "Write your first Godot test with xUnit and choose a shared engine fixture."
tagline: "Learn how to write your first Godot test with xUnit."
keywords: "Godot xUnit, Godot C# unit testing"
---

# Testing with xUnit

Use a headless Godot instance to check that a node enters the scene tree.
The tests in an xUnit collection share that instance.

From the game directory, add the [xUnit host](/hosts/xunit)
and run the generated tests.

```bash
dnx 2dog add --xunit
dotnet test --project MyGame.xunit
```

## Your first test

In `BasicTests.cs`, add the test class to `HeadlessCollection` and take a
`HeadlessFixture` in the constructor.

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

The fixture gives you access to the running engine through `godot`.
The `finally` block frees the node even if the assertion fails, so the
next test starts with a clean tree.

The fixture exposes `Engine`, `GodotInstance`, `Tree`, `Input` and `Errors`.
Run the same test command again to check your new test.

## Choose a fixture

| Collection | Constructor argument | Mode |
|------------|----------------------|------|
| `HeadlessCollection` | `HeadlessFixture godot` | Headless (`--headless`); Windows, Linux, macOS |
| `RenderingCollection` | `Fixture godot` | Rendering; Windows, Linux, and macOS (via 2dog's main-thread runner) |

Run Godot collections one at a time. Each collection shuts down its
engine before the next one starts.

Keep headless and rendering collections in separate test projects.
Switching display modes on restart can crash Godot, so 2dog rejects
that change in the same process.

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

Use the constructor for setup and `IDisposable.Dispose()` for cleanup
before and after each test. For asynchronous work, implement
`IAsyncLifetime.InitializeAsync()` and `IAsyncLifetime.DisposeAsync()`.
For setup shared across tests, use a
[collection fixture](https://xunit.net/docs/shared-context).

### Test combinations of inputs

Pass strings, numbers and other plain C# values in `[MemberData]`.
xUnit reads them before Godot starts. Creating a `NodePath` or `StringName`
there can [crash discovery](/known-issues/xunit-discovery).

Use `TestMatrix.Pairwise` to cover pairs of inputs or
`TestMatrix.Combinatorial` to try every combination. Supply the rows to
a theory with `[MemberData(nameof(Cases))]`.

```csharp
public static IEnumerable<object?[]> Cases => TestMatrix.Pairwise(
    ["easy", "hard"], [1, 2, 4], [true, false]);
```

If the rows must contain Godot objects, use `DisableDiscoveryEnumeration = true`
and create the objects when the test runs.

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
