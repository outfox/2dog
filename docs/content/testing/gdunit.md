---
title: Testing GDScript with GdUnit
description: "Understand how the 2dog host changes GdUnit execution, resource isolation and test reporting."
tagline: "Learn how 2dog runs your GdUnit tests and keeps their resources apart."
keywords: "GdUnit4, GDScript unit testing, Godot unit testing"
---

# Testing GDScript with GdUnit

Run GDScript tests with `dotnet test`, even if your game has no C# code.
The [GdUnit host](/hosts/gdunit) starts Godot without a window and runs
the suites in a private copy of your project.

## Run through .NET

The host bundles GdUnit. If your game already includes `addons/gdUnit4`,
resolve that conflict before running the host. It rejects a second copy.

From the game directory, add the host once and run its tests.

```bash
dnx 2dog add --gdunit
dotnet test --project MyGame.gdunit
```

If the root [test runner](/testing/#test-runners) is still VSTest, run
`dotnet test` inside `MyGame.gdunit/`. With Microsoft.Testing.Platform
(MTP) selected at the root, `dotnet test` runs GdUnit alongside your
[xUnit](./xunit) and [NUnit](./nunit) projects.

### Run a single test

Open `MyGame.gdunit/tests/example_test.gd` to see the generated test.

```gdscript
extends GdUnitTestSuite

func test_answer() -> void:
    assert_int(21 * 2).is_equal(42)
```

List the tests and look for `test_answer`. The second command selects
that test by name.

```bash
dotnet test --project MyGame.gdunit --list-tests
dotnet test --project MyGame.gdunit --gdunit-filter "*test_answer"
```

The filter matches the full name, including capitalization. Use `*` for
any sequence of characters or `?` for one. The host accepts MTP options.
To select a [parameterized row](https://godot-gdunit-labs.github.io/gdUnit4/latest/advanced_testing/paramerized_tests/),
use [`--filter-uid`](https://learn.microsoft.com/dotnet/core/testing/microsoft-testing-platform-cli-options).
Each row's ID includes its resource path, method and index.

## Test a private project copy

Load the scene you want to test explicitly. The host replaces the main
scene but keeps autoloads, resource IDs and `res://` paths. Your scripts
can still use C# components. For C# test suites, use xUnit or NUnit.
The host doesn't load GdUnit4Net.

Each discovery or execution request imports a fresh writable copy under
[the artifact directory](/configuration/gdunit#artifacts). Your original
files and import cache stay untouched. If a suite is missing, check
`TestRoots`. The host makes those folders visible in the copy, even under
an ignored host folder. Nested `.gdignore` directories still apply.

## Results and lifecycle

Listing tests starts Godot and your autoloads. Suite hooks and test
bodies wait until execution. Selected tests run one at a time on the
engine thread in the same session.

Failed assertions include the GDScript line number even in Release
builds. The private project keeps call stacks enabled. The adapter marks
skipped tests as skipped. Test errors, suite failures and unexpected
native Godot warnings or errors can fail the run.

::: details Hooks, retries and cancellation
GdUnit session hooks still run and write reports in the private project.
The host disables retries and fail-fast mode.

Canceling stops an active import or gives GdUnit five seconds to shut
down. Neither cancellation nor [host timeouts](/configuration/gdunit#execution-options)
can interrupt a blocked native call.
:::

See [GdUnit's test suite guide](https://godot-gdunit-labs.github.io/gdUnit4/latest/testing/test-suite/)
for writing tests and [GdUnit configuration](/configuration/gdunit) for
runner settings.
