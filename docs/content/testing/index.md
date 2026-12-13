---
title: Godot Unit Testing
description: "Test your Godot game with GdUnit, xUnit or NUnit, from a first test to signals and simulated input."
tagline: "Learn how to test your Godot game, from a first test to simulated input."
keywords: "Godot unit testing, Godot C# unit testing"
---

# Testing

Use `dotnet test` to load a Godot scene, click a button and check which
signal it emits. A test host starts Godot for you. Code that doesn't use
Godot can stay in your regular unit tests.

![Illus. Moritz Voss: a white anthro dog in a hacker hoodie and their robot dog sniffing the ground](../img/2dog-investigation.png)
*"Find those bugs, wherever they hide."*

## Choose your framework

From the directory containing `project.godot`, run the command for the
framework you use.

| Framework | Use it to | Add the host |
| --- | --- | --- |
| [xUnit](./xunit) | Share one engine across C# test classes | `dnx 2dog add --xunit` |
| [NUnit](./nunit) | Start a fresh engine for each C# fixture | `dnx 2dog add --nunit` |
| [GdUnit](./gdunit) | Run GDScript suites in a private copy of the game | `dnx 2dog add --gdunit` |

Run `dotnet test` from the same directory. To run one project, use its
folder name, for example `dotnet test --project MyGame.xunit`.

Both C# hosts let you wait for frames, check signals and simulate input.
They check for unexpected Godot errors automatically. For windowed tests
on macOS, choose xUnit. GdUnit runs headlessly and can load scenes with
C# components.

::: details xUnit vs. NUnit differences
| Capability | xUnit | NUnit |
|------------|-------|-------|
| Engine shared across classes | Collection fixture | One engine per fixture class |
| Rendering on macOS | Main-thread runner included | Headless only; use xUnit for windowed macOS tests |
| Class-wide configuration matrix | Separate fixture types and collections | `[TestFixture(...)]` |
| Method input combinations | `TestMatrix` with `[MemberData]` | `[Combinatorial]` and `[Pairwise]` |
:::

For a custom C# runner, start with [FixtureBase](/api/fixture-base).

## Test runners

All three hosts use Microsoft.Testing.Platform (MTP). When you add a test
host, 2dog creates `global.json` in the solution root unless it already
exists.

If `dotnet test` still uses VSTest, run [`dnx 2dog doctor`](/cli/doctor)
and look for `layout.test-runner`. Check that the root `global.json` includes
this setting. Keep any existing SDK settings.

```json
{ "test": { "runner": "Microsoft.Testing.Platform" } }
```



See Microsoft's [`dotnet test` guide](https://learn.microsoft.com/dotnet/core/testing/unit-testing-with-dotnet-test)
for runner options such as `--coverage`.

## Find a guide

To wait for frames, check a signal or verify that a node was freed, see
[Writing engine tests](/testing/writing-tests). For clicks, keystrokes
and mouse movement, see [Simulating input](/testing/input).

For coverage and runner configuration, see [xUnit](/configuration/xunit#microsoft-testing-platform),
[NUnit](/configuration/nunit#microsoft-testing-platform) or
[GdUnit](/configuration/gdunit#select-the-runner).
