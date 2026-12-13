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

Create `MyGame.xunit/SceneTests.cs` beside `BasicTests.cs`. Add the class
to `HeadlessCollection` so xUnit passes the running `HeadlessFixture` to
its constructor.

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

Run `dotnet test --project MyGame.xunit` again. `NodeEntersTree` checks
that adding a node to the root puts it in the scene tree. The `finally`
block frees the node even if the assertion fails.

Use `godot.Tree` to reach the scene tree. The [fixture](/api/fixture-base#properties)
also exposes `Engine`, `GodotInstance`, `Input` and `Errors`.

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
Define the collection in your test assembly so xUnit can discover it.
This example passes OpenGL arguments to `FixtureBase` and prevents the
collection from running in parallel.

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

2dog runs tests, async continuations and fixture cleanup on the thread
that started Godot. Avoid `Task.Run` and `ConfigureAwait(false)` when
you need to access Godot objects.

::: details Custom entry points and test frameworks
On Windows, the collection thread uses STA. 2dog supplies a comctl32 v6
manifest unless you set `ApplicationManifest`.

On macOS, 2dog wraps xUnit's generated entry point so Godot collections
run on the process main thread. If you supply your own entry point,
call `GodotTestThread.RunMain` there.

To use another xUnit test framework, set `TwoDogGodotTestThread` to
`false` in the test project and run collections through
`GodotTestThread.Run`. On macOS, keep the call to `RunMain`.
:::

## Next steps

To wait for a frame or check how often a signal fires, see
[Writing engine tests](/testing/writing-tests). For a test that clicks
a button, see [Simulating input](/testing/input#click-a-control).

To collect coverage or use editor APIs, see
[xUnit configuration](/configuration/xunit).
