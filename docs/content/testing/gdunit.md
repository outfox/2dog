---
title: Testing GDScript with GdUnit
description: "Understand how the 2dog host changes GdUnit execution, resource isolation and test reporting."
tagline: "Learn how 2dog runs your GdUnit tests and keeps their resources apart."
keywords: "GdUnit4, GDScript unit testing, Godot unit testing"
---

# Testing GDScript with GdUnit

Use [GdUnit's documentation](https://godot-gdunit-labs.github.io/gdUnit4/latest/) ([test suites](https://godot-gdunit-labs.github.io/gdUnit4/latest/testing/test-suite/), [parameterized tests](https://godot-gdunit-labs.github.io/gdUnit4/latest/advanced_testing/paramerized_tests/)) for framework APIs. This page covers how the 2dog host alters execution and reporting. To add the host, see [GdUnit host](/hosts/gdunit); for MSBuild setup, `GdUnitOptions`, and artifacts, see [GdUnit configuration](/configuration/gdunit).

## Run through .NET

Run commands from the project root (see [Test runners](/testing/#test-runners) for `global.json`, or run inside `MyGame.gdunit/`):

```bash
dotnet test --project MyGame.gdunit
dotnet test --project MyGame.gdunit --list-tests
dotnet test --project MyGame.gdunit --gdunit-filter "*test_answer"
```

Plain `dotnet test` runs GdUnit alongside [xUnit](/testing/xunit) and [NUnit](/testing/nunit) hosts. Use MTP options rather than GdUnit's standalone CLI flags.

`--gdunit-filter` matches fully qualified test names with case-sensitive `*` and `?` wildcards. Parameterized rows receive stable UIDs (resource path, method, and row index) selectable via MTP's [`--filter-uid`](https://learn.microsoft.com/dotnet/core/testing/microsoft-testing-platform-cli-options).

## Test a private project copy

Each discovery or execution request imports a fresh, writable copy of your game into the [artifact directory](/configuration/gdunit#artifacts), preserving `res://` paths, resource UIDs, and autoloads while leaving your source tree and import cache untouched.

- Only configured `TestRoots` are unhidden in the copy (even under a `.gdignore` host folder); nested `.gdignore` directories stay excluded.
- The host replaces the game's main scene; load scenes explicitly in tests.
- Discovery starts the engine and autoloads without running test bodies or suite hooks; execution reuses that session for selected cases.
- `2dog.gdunit` bundles a pinned, unmodified GdUnit release and rejects a project-local `addons/gdUnit4` copy to prevent version conflicts.

## Results and lifecycle

Assertions, skips, test errors, suite lifecycle failures, and unexpected native Godot warnings or errors all map to MTP failures. GDScript call stacks remain enabled in the private copy, so Release builds still report assertion line numbers.

The host disables GdUnit's flaky-test retries and fail-fast mode while keeping session hooks intact (their reports stay in the private project).

On MTP cancellation, the host stops any active import process or requests GdUnit teardown with a five-second grace period. [Host timeouts](/configuration/gdunit#execution-options) bound import and session runs, though neither can interrupt a blocked native call.

## Scope

The host runs GDScript suites headlessly, serializing requests on Godot's owner thread. Scenes may use C# game components, but the host does not load GdUnit4Net's C# test adapter; use [xUnit](/testing/xunit) or [NUnit](/testing/nunit) for C# test suites.
