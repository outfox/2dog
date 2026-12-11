---
title: Godot Unit Testing with NUnit
description: "Write Godot tests with NUnit's headless or rendering fixture."
tagline: "Learn how to write your first Godot tests with NUnit."
keywords: "Godot NUnit, Godot C# unit testing"
---

# Testing with NUnit

Add and run an NUnit host from your Godot project directory (see [NUnit host](/hosts/nunit) for setup details):

```bash
dnx 2dog add --nunit
dotnet test --project MyGame.nunit
```

Extend the generated `BasicTests.cs` with tests for your game.

## Your first test

Derive from `GodotTestFixture`. Its `EngineFixture` property exposes `Engine`, `GodotInstance`, `Tree`, `Input`, and `Errors` for a headless engine owned by that fixture class:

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

Clean up objects each test creates; see [Writing engine tests](/testing/writing-tests) for scene loading, frame waits, signal helpers, and error checks. Use `using Timer = Godot.Timer;` (or `global::Godot.Timer`) because the inherited `Godot` compatibility property shadows the `Godot` namespace inside derived classes.

## Choose a fixture

| Base class | Mode |
|------------|------|
| `GodotTestFixture` | Headless (`--headless`); Windows, Linux, macOS |
| `GodotRenderingTestFixture` | Rendering; Windows (STA + comctl32) and Linux (requires display) |

Each NUnit fixture class owns its own engine (no cross-class sharing). On macOS, NUnit's standard runner does not reserve the process main thread, so use `GodotTestFixture` (or [xUnit's `RenderingCollection`](/testing/xunit) for windowed macOS tests).

Keep headless and rendering fixtures in separate test projects; native Godot can crash if one process switches display modes between restarts, so 2dog rejects the switch.

::: details Custom engine arguments
Override `CreateFixture()` in either base class to pass custom Godot arguments:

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

- **Lifecycle hooks:** Add `[SetUp]` / `[TearDown]` (per test) or `[OneTimeSetUp]` / `[OneTimeTearDown]` (per fixture). All support `async Task`.
- **Parameterized fixtures:** Use NUnit's [`[TestFixture(...)]`](https://docs.nunit.org/articles/nunit/writing-tests/attributes/testfixture.html#parameterized-test-fixtures) to run a class across configurations (each gets its own engine). Pass only plain .NET values and create Godot objects after the engine starts.
- **Method data:** Use `[TestCase]`, `[Combinatorial]`, and `[Pairwise]` ([NUnit data attributes](https://docs.nunit.org/articles/nunit/writing-tests/attributes/pairwise.html)).

## Threading and runner rules

Keep Godot access on the engine's owner thread. Do not override the inherited `[SingleThreaded]`, `[NonParallelizable]`, or `[FixtureLifeCycle(LifeCycle.SingleInstance)]` attributes, and avoid `Task.Run`, `ConfigureAwait(false)`, `[Timeout]`, or `[RequiresThread]` around Godot calls. For cancellation, use `[CancelAfter]` (see [NUnit configuration](/configuration/nunit#microsoft-testing-platform)).

## Next steps

- [Writing engine tests](/testing/writing-tests): frame waits, signals, cleanup, and error assertions
- [Simulating input](/testing/input): clicking controls and sending input events
- [NUnit configuration](/configuration/nunit): packages, MTP settings, and Editor API tests
