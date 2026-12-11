---
title: Godot Unit Testing
description: "Test your Godot game with GdUnit, xUnit or NUnit, from a first test to signals and simulated input."
tagline: "Learn how to test your Godot game, from a first test to simulated input."
keywords: "Godot unit testing, Godot C# unit testing"
---

# Testing

Load scenes, click buttons, and assert signals from `dotnet test`. 2dog runs a real embedded Godot engine, so tests exercise your game's scripts and resources.

![Illus. Moritz Voss: a white anthro dog in a hacker hoodie and their robot dog sniffing the ground](../img/2dog-investigation.png)
*"Find those bugs, wherever they hide."*

## Choose your framework

Test hosts are opt-in: add one with `dnx 2dog add --xunit`, `--nunit`, or `--gdunit`. For custom runners, build on [`FixtureBase`](/api/fixture-base).

:::: columns
::: column xUnit (C#)
- Headless and rendering collections
- Shares one engine across test classes
- Windowed macOS tests via main-thread runner
- `TestMatrix` combinatorial and pairwise rows
:::
::: column NUnit (C#)
- Headless on all desktop platforms; rendering on Windows and Linux
- One engine per fixture class or `[TestFixture(...)]`
- Async setup and teardown hooks
- Built-in `[Combinatorial]` and `[Pairwise]`
:::
::: column GdUnit (GDScript)
- Runs GDScript suites headlessly via `dotnet test`
- Supports pure GDScript games and scenes with C# components
- Imports an isolated private copy of your project per run
- Ships a pinned official GdUnit release
:::
::::

Both C# integrations (xUnit and NUnit) provide frame waits, signal expectations, input simulation, async lifecycle support, and automatic Godot error checks.

::: details xUnit vs. NUnit differences
| Capability | xUnit | NUnit |
|------------|-------|-------|
| Engine shared across classes | Collection fixture | One engine per fixture class |
| Rendering on macOS | Main-thread runner included | Headless only; use xUnit for windowed macOS tests |
| Class-wide configuration matrix | Separate fixture types and collections | `[TestFixture(...)]` |
| Method input combinations | `TestMatrix` with `[MemberData]` | `[Combinatorial]` and `[Pairwise]` |
:::

## Test runners

All three hosts run on Microsoft.Testing.Platform (MTP):

| Host | MTP integration | Setup |
|------|-----------------|-------|
| xUnit | Upstream xUnit runner with 2dog's owner-thread entry point | [xUnit configuration](/configuration/xunit#microsoft-testing-platform) |
| NUnit | Official NUnit adapter bridge | [NUnit configuration](/configuration/nunit#microsoft-testing-platform) |
| GdUnit | 2dog's MTP adapter driving the embedded GDScript runner | [GdUnit configuration](/configuration/gdunit#select-the-runner) |

Adding a test host creates a root `global.json` (leaving any existing file untouched) so plain `dotnet test` runs every host on MTP:

```json
{ "test": { "runner": "Microsoft.Testing.Platform" } }
```

[`2dog doctor`](/cli/doctor) flags stale VSTest setups (`layout.test-runner`). See Microsoft's [`dotnet test` guide](https://learn.microsoft.com/dotnet/core/testing/unit-testing-with-dotnet-test) for runner options such as `--coverage`.

## Find a guide

| Task | Guide |
|------|-------|
| Write C# tests | [xUnit](/testing/xunit) or [NUnit](/testing/nunit) |
| Run GDScript suites through `dotnet test` | [GdUnit](/testing/gdunit) |
| Wait for frames, check signals, or verify deletion | [Writing engine tests](/testing/writing-tests) |
| Click controls or send keyboard events | [Simulating input](/testing/input) |
| Configure packages, variants, or runner options | [xUnit](/configuration/xunit), [NUnit](/configuration/nunit), or [GdUnit](/configuration/gdunit) |

::: tip Keep pure logic tests lightweight
Code that does not touch Godot can stay in ordinary unit tests. Use a 2dog fixture only when behavior depends on scenes, resources, or Godot's main loop.
:::
