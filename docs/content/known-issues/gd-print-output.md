---
title: GD.Print in Tests
description: "Why GD.Print output is hidden during dotnet test, how to make it visible, and why framework test output APIs are recommended."
tagline: "Missing GD.Print output in your tests? Learn how to see it again."
---

# `GD.Print` Output Not Visible in Tests

## Read the engine log {#seeing-raw-gd-print-output}

Run the test host directly to see `GD.Print` messages alongside the engine
and fixture logs. Choose the command for your test project.

| Host | Command |
| --- | --- |
| xUnit | `dotnet run --project MyGame.xunit` |
| NUnit | `dotnet run --project MyGame.nunit` |
| GdUnit | `dotnet run --project MyGame.gdunit` |

Godot writes to the process's standard output. Microsoft.Testing.Platform
hides that output by default under `dotnet test`. This also applies to
GDScript's `print()` in GdUnit.

If you need to keep using `dotnet test` in CI, set
[`TWODOG_GODOT_LOG_DIR`](/configuration/environment-variables#debugging-and-diagnostics)
to save a log per xUnit or NUnit fixture. For GdUnit, open
[`godot.log`](/configuration/gdunit#artifacts) in the run's artifact directory.

## Attach output to a test result {#prefer-per-test-output-apis}

Use the test framework's output API to see messages next to a failed test
in your IDE.

### xUnit

Inject `ITestOutputHelper` into the test class.

```csharp
[Collection<HeadlessCollection>]
public class MyTests(HeadlessFixture godot, ITestOutputHelper output)
{
    [Fact]
    public void MyTest()
    {
        output.WriteLine(godot.Tree.Root.GetPath().ToString());
    }
}
```

To see messages from the helper while the test runs, enable live output.

```bash
dotnet test --project MyGame.xunit --show-live-output on
```

### NUnit

Use `TestContext.Out.WriteLine(...)` to attach a message to the result.
For progress while a test runs, use `TestContext.Progress.WriteLine(...)`.
