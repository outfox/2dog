---
title: Godot Unit Testing with NUnit
description: "Write Godot tests with NUnit's headless or rendering fixture."
tagline: "Learn how to write your first Godot tests with NUnit."
keywords: "Godot NUnit, Godot C# unit testing"
---

# Testing with NUnit

Test a Godot timer without opening a game window. Each NUnit fixture
starts its own engine, which its tests share.

From your game directory, add the [NUnit host](/hosts/nunit) and run the
generated tests.

```bash
dnx 2dog add --nunit
dotnet test --project MyGame.nunit
```

## Your first test

Create `MyGame.nunit/TimerTests.cs` beside `BasicTests.cs`. Derive the
class from `GodotTestFixture` to access the running engine through
`EngineFixture`.

```csharp
using Godot;
using Timer = Godot.Timer;
using NUnit.Framework;
using twodog.Testing.NUnit;

public class TimerTests : GodotTestFixture
{
    [Test]
    public async Task TimerEmitsTimeout()
    {
        var timer = new Timer { OneShot = true, WaitTime = 0.01 };
        try
        {
            EngineFixture.Tree.Root.AddChild(timer);
            using var timeout = GodotAssert.ExpectSignal(
                timer, Timer.SignalName.Timeout);
            timer.Start();
            await timeout.WaitAsync(EngineFixture);
            timeout.AssertEmitted();
        }
        finally { timer.Free(); }
    }
}
```

Run `dotnet test --project MyGame.nunit` again. The test listens for
`Timeout` before starting the timer. The wait advances Godot until the
signal arrives. The `finally` block frees the timer even if the test fails.

The `Timer` alias avoids a name conflict with the inherited `Godot` property.
You can also write `global::Godot.Timer`.

## Choose a fixture

| Base class | Mode |
|------------|------|
| `GodotTestFixture` | Headless (`--headless`); Windows, Linux, macOS |
| `GodotRenderingTestFixture` | Rendering; Windows (STA + comctl32) and Linux (requires display) |

Both fixtures expose `Engine`, `GodotInstance`, `Tree`, `Input` and `Errors`
through `EngineFixture`.

For a windowed test on macOS, use
[xUnit's rendering collection](/testing/xunit). NUnit's standard runner
doesn't reserve the process main thread.

Use separate projects for headless and rendering tests. Switching display
modes when restarting Godot can crash the process, so 2dog rejects it.

::: details Custom engine arguments
Override `CreateFixture()` in either base class. This rendering fixture
selects OpenGL for the tests in `UiTests`.

```csharp
public class OpenGl3Fixture()
    : twodog.Testing.FixtureBase("--rendering-driver", "opengl3");

public class UiTests : GodotRenderingTestFixture
{
    protected override twodog.Testing.FixtureBase CreateFixture()
        => new OpenGl3Fixture();
}
```
:::

## Setup and test data

Choose when NUnit should create and clean up your test data. These methods
can return `async Task`.

| Lifetime | Set up | Clean up |
| --- | --- | --- |
| Each test | `[SetUp]` | `[TearDown]` |
| Once per fixture | `[OneTimeSetUp]` | `[OneTimeTearDown]` |

### Run the same test with different values

Use `[TestCase]` for individual examples. To combine several sets of
values, use [NUnit's data attributes](https://docs.nunit.org/articles/nunit/writing-tests/attributes/pairwise.html).
`[Combinatorial]` tries every combination. `[Pairwise]` covers each pair
of values with fewer cases.

If the entire class needs to run under different configurations, use
[parameterized fixtures](https://docs.nunit.org/articles/nunit/writing-tests/attributes/testfixture.html#parameterized-test-fixtures).
Each `[TestFixture(...)]` gets its own engine. Pass plain .NET values and
wait until the engine starts to create Godot objects.

## Threading and runner rules

Keep Godot calls on the thread that started the engine. Avoid `Task.Run`
and `ConfigureAwait(false)` around those calls. For cancellation, use
[`[CancelAfter]`](/configuration/nunit#microsoft-testing-platform).
`[Timeout]` and `[RequiresThread]` can move work to another thread.

Leave the base class's threading and lifetime attributes in place.
`[SingleThreaded]` and `[NonParallelizable]` keep tests on one thread.
`[FixtureLifeCycle(LifeCycle.SingleInstance)]` keeps one instance for
the fixture.

## Next steps

To wait for a frame or check how often a signal fires, see
[Writing engine tests](/testing/writing-tests). For a test that clicks
a button, see [Simulating input](/testing/input#click-a-control).

To collect coverage or use editor APIs, see
[NUnit configuration](/configuration/nunit).
